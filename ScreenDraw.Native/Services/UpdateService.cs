using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScreenDraw.Models;

namespace ScreenDraw.Services;

public sealed class UpdateManifest
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";

    [JsonPropertyName("exe_download_url")]
    public string ExeDownloadUrl { get; set; } = "";

    [JsonPropertyName("mac_download_url")]
    public string MacDownloadUrl { get; set; } = "";

    [JsonPropertyName("linux_download_url")]
    public string LinuxDownloadUrl { get; set; } = "";

    [JsonPropertyName("download_url")]
    public string FallbackDownloadUrl { get; set; } = "";

    public string GetPlatformDownloadUrl()
    {
        if (OperatingSystem.IsWindows())
            return !string.IsNullOrWhiteSpace(ExeDownloadUrl) ? ExeDownloadUrl : FallbackDownloadUrl;
        if (OperatingSystem.IsMacOS())
            return !string.IsNullOrWhiteSpace(MacDownloadUrl) ? MacDownloadUrl : FallbackDownloadUrl;
        return !string.IsNullOrWhiteSpace(LinuxDownloadUrl) ? LinuxDownloadUrl : FallbackDownloadUrl;
    }
}

public static class UpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public static readonly string StagedUpdatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        OperatingSystem.IsWindows() ? ".screen_draw_staged_update.exe" : ".screen_draw_staged_update_bin");

    static UpdateService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"ScreenDrawUpdater/{App.AppVersion}");
    }

    public static Version ParseVersion(string v)
    {
        var clean = (v ?? "").Trim().TrimStart('v', 'V');
        return Version.TryParse(clean, out var parsed) ? parsed : new Version(0, 0, 0);
    }

    public static async Task<UpdateManifest?> CheckForUpdatesAsync(AppConfig cfg, bool manualTest = false)
    {
        var url = (cfg.UpdateManifestUrl ?? "").Trim();
        UpdateManifest? info = null;

        try
        {
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var raw = await Http.GetStringAsync(url);
                raw = raw.TrimStart('\uFEFF');
                info = JsonSerializer.Deserialize<UpdateManifest>(raw);
            }
            else if (!string.IsNullOrEmpty(url) && File.Exists(url))
            {
                var raw = (await File.ReadAllTextAsync(url)).TrimStart('\uFEFF');
                info = JsonSerializer.Deserialize<UpdateManifest>(raw);
            }
        }
        catch
        {
            info = null;
        }

        if (info == null && manualTest)
        {
            info = new UpdateManifest
            {
                Version = "5.1.0",
                Notes = "• Native C# / Avalonia Cross-Platform Engine (Windows, macOS & Linux)\n• Klipy Animated GIFs, Emoji Stamp, and Automatic Self-Updater."
            };
        }

        if (info == null || string.IsNullOrWhiteSpace(info.Version))
            return null;

        var remoteVer = ParseVersion(info.Version);
        var currentVer = ParseVersion(App.AppVersion);

        if (manualTest)
        {
            if (remoteVer <= currentVer)
                info.Version = "5.1.0";
            return info;
        }

        if (remoteVer > currentVer && !string.Equals(info.Version, cfg.DismissedVersion, StringComparison.OrdinalIgnoreCase))
            return info;

        return null;
    }

    public static async Task<string> DownloadUpdateAsync(UpdateManifest manifest)
    {
        var url = manifest.GetPlatformDownloadUrl().Trim();
        if (string.IsNullOrEmpty(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("No download URL configured for this platform in update_manifest.json.");

        var bytes = await Http.GetByteArrayAsync(url);
        await File.WriteAllBytesAsync(StagedUpdatePath, bytes);
        return StagedUpdatePath;
    }

    public static bool TryApplyPendingUpdateOnStartup()
    {
        var cfg = AppConfig.Load();
        if (string.IsNullOrWhiteSpace(cfg.PendingUpdatePath) || !File.Exists(cfg.PendingUpdatePath))
            return false;

        var staged = cfg.PendingUpdatePath;
        cfg.PendingUpdatePath = "";
        cfg.PendingUpdateVersion = "";
        cfg.Save();

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe))
            return false;

        return LaunchSelfSwap(staged, currentExe);
    }

    private static bool CanWriteToDirectory(string dirPath)
    {
        try
        {
            var probe = Path.Combine(dirPath, $".sd_write_test_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool LaunchSelfSwap(string stagedPath, string targetExePath)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var targetDir = Path.GetDirectoryName(targetExePath) ?? "";
                bool needsElevation = !string.IsNullOrEmpty(targetDir) && !CanWriteToDirectory(targetDir);
                int currentPid = Environment.ProcessId;

                var psPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "_sd_updater.ps1");
                string Esc(string s) => s.Replace("'", "''");
                var psScript =
                    $"$oldPid = {currentPid}\r\n" +
                    $"$staged = '{Esc(stagedPath)}'\r\n" +
                    $"$target = '{Esc(targetExePath)}'\r\n" +
                    "try { Wait-Process -Id $oldPid -Timeout 6 -ErrorAction SilentlyContinue } catch {}\r\n" +
                    "try { Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue } catch {}\r\n" +
                    "for ($i = 0; $i -lt 30; $i++) {\r\n" +
                    "  Start-Sleep -Milliseconds 300\r\n" +
                    "  try {\r\n" +
                    "    Move-Item -LiteralPath $staged -Destination $target -Force -ErrorAction Stop\r\n" +
                    "    break\r\n" +
                    "  } catch {}\r\n" +
                    "}\r\n" +
                    "Start-Process -FilePath $target\r\n" +
                    "Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\r\n";
                File.WriteAllText(psPath, psScript);

                var args = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{psPath}\"";
                if (needsElevation)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = args,
                        Verb = "runas",
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });
                }
                else
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = args,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                return true;
            }
            else
            {
                // macOS & Linux self-replace script
                var shPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "_sd_updater.sh");
                var sh = "#!/bin/sh\n" +
                         "sleep 1\n" +
                         $"chmod +x \"{stagedPath}\"\n" +
                         $"mv -f \"{stagedPath}\" \"{targetExePath}\"\n" +
                         $"\"{targetExePath}\" &\n" +
                         "rm -f \"$0\"\n";
                File.WriteAllText(shPath, sh);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "/bin/sh",
                    Arguments = $"\"{shPath}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                return true;
            }
        }
        catch
        {
            return false;
        }
    }
}
