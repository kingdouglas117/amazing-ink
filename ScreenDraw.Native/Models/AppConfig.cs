using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenDraw.Models;

public sealed class AppConfig
{
    public static readonly string ConfigFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".screen_draw_config.json");

    [JsonPropertyName("binds")]
    public Dictionary<string, string> Binds { get; set; } = DefaultBinds();

    [JsonPropertyName("update_manifest_url")]
    public string UpdateManifestUrl { get; set; } = "https://kingdouglas117.github.io/amazing-ink/update_manifest.json";

    [JsonPropertyName("dismissed_version")]
    public string DismissedVersion { get; set; } = "";

    [JsonPropertyName("pending_update_version")]
    public string PendingUpdateVersion { get; set; } = "";

    [JsonPropertyName("pending_update_path")]
    public string PendingUpdatePath { get; set; } = "";

    [JsonPropertyName("klipy_api_key")]
    public string KlipyApiKey { get; set; } = "";

    [JsonPropertyName("klipy_customer_id")]
    public string KlipyCustomerId { get; set; } = "";

    public static Dictionary<string, string> DefaultBinds() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["toggle_mode"] = "insert",
        ["cycle_shape"] = "f2",
        ["toggle_dock_hide"] = "f3",
        ["size_down"] = "[",
        ["size_up"] = "]",
        ["clear_canvas"] = "delete",
        ["undo_stroke"] = "home",
        ["toggle_hide"] = "page up",
        ["toggle_app_hide"] = "page down",
        ["quit_app"] = "end"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static AppConfig Load()
    {
        var cfg = new AppConfig();
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                var raw = File.ReadAllText(ConfigFilePath);
                var parsed = JsonSerializer.Deserialize<AppConfig>(raw, JsonOptions);
                if (parsed != null)
                {
                    var defaults = DefaultBinds();
                    if (parsed.Binds != null)
                    {
                        foreach (var kv in parsed.Binds)
                        {
                            if (!string.IsNullOrWhiteSpace(kv.Value))
                                defaults[kv.Key] = kv.Value.Trim().ToLowerInvariant();
                        }
                    }
                    cfg.Binds = defaults;
                    if (!string.IsNullOrWhiteSpace(parsed.UpdateManifestUrl))
                    {
                        cfg.UpdateManifestUrl = parsed.UpdateManifestUrl.Replace(
                            "kingdouglas117.github.io/screendraw/",
                            "kingdouglas117.github.io/amazing-ink/",
                            StringComparison.OrdinalIgnoreCase);
                    }
                    cfg.DismissedVersion = parsed.DismissedVersion ?? "";
                    cfg.PendingUpdateVersion = parsed.PendingUpdateVersion ?? "";
                    cfg.PendingUpdatePath = parsed.PendingUpdatePath ?? "";
                    cfg.KlipyApiKey = parsed.KlipyApiKey ?? "";
                    cfg.KlipyCustomerId = parsed.KlipyCustomerId ?? "";
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupted config
        }

        if (string.IsNullOrWhiteSpace(cfg.KlipyCustomerId))
        {
            cfg.KlipyCustomerId = Guid.NewGuid().ToString("N");
        }

        return cfg;
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(ConfigFilePath, json);
        }
        catch
        {
            // Ignore write errors
        }
    }

    public AppConfig Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonOptions);
        return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
    }
}
