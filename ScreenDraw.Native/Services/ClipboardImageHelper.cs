using System.Diagnostics;
using SkiaSharp;

namespace ScreenDraw.Services;

/// <summary>
/// Cross-platform clipboard image reader for Windows, macOS, and Linux.
/// </summary>
public static class ClipboardImageHelper
{
    public static async Task<SKBitmap?> TryGetClipboardImageAsync()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return await TryGetWindowsClipboardImageAsync();
            }
            if (OperatingSystem.IsMacOS())
            {
                return await TryGetMacClipboardImageAsync();
            }
            if (OperatingSystem.IsLinux())
            {
                return await TryGetLinuxClipboardImageAsync();
            }
        }
        catch
        {
            // Fall through to null
        }
        return null;
    }

    private static async Task<SKBitmap?> TryGetWindowsClipboardImageAsync()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"sd_clip_{Guid.NewGuid():N}.png");
        try
        {
            var ps = $"Add-Type -AssemblyName System.Windows.Forms; " +
                     $"$img = [System.Windows.Forms.Clipboard]::GetImage(); " +
                     $"if ($img -ne $null) {{ $img.Save('{tmp}', [System.Drawing.Imaging.ImageFormat]::Png); $img.Dispose() }}";
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -STA -Command \"{ps}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            if (proc != null)
                await proc.WaitForExitAsync();

            if (File.Exists(tmp))
            {
                var bytes = await File.ReadAllBytesAsync(tmp);
                return SKBitmap.Decode(bytes);
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
        return null;
    }

    private static async Task<SKBitmap?> TryGetMacClipboardImageAsync()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"sd_clip_{Guid.NewGuid():N}.png");
        try
        {
            // Built-in AppleScript works on macOS with zero third-party tools
            var script = $"try\nset theData to the clipboard as «class PNGf»\nset f to open for access POSIX file \"{tmp}\" with write permission\nwrite theData to f\nclose access f\nend try";
            var psi = new ProcessStartInfo
            {
                FileName = "osascript",
                ArgumentList = { "-e", script },
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            if (proc != null)
                await proc.WaitForExitAsync();

            if (File.Exists(tmp))
            {
                var bytes = await File.ReadAllBytesAsync(tmp);
                return SKBitmap.Decode(bytes);
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
        return null;
    }

    private static async Task<SKBitmap?> TryGetLinuxClipboardImageAsync()
    {
        foreach (var (cmd, args) in new[]
        {
            ("xclip", "-selection clipboard -t image/png -o"),
            ("wl-paste", "--type image/png")
        })
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = cmd,
                    Arguments = args,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using var proc = Process.Start(psi);
                if (proc == null) continue;
                using var ms = new MemoryStream();
                await proc.StandardOutput.BaseStream.CopyToAsync(ms);
                await proc.WaitForExitAsync();
                if (proc.ExitCode == 0 && ms.Length > 0)
                {
                    var bmp = SKBitmap.Decode(ms.ToArray());
                    if (bmp != null) return bmp;
                }
            }
            catch
            {
                // Try next utility
            }
        }
        return null;
    }
}
