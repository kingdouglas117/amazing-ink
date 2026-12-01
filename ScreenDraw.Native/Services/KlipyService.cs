using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace ScreenDraw.Services;

public sealed record KlipyGifItem(string Id, string Title, string PreviewUrl, string FullUrl);

/// <summary>
/// Klipy GIF API v1 client (with v2 Tenor-compatible fallback).
/// </summary>
public sealed class KlipyService
{
    public const string ApiBase = "https://api.klipy.com";
    public const string DashboardUrl = "https://klipy.com/partner-dashboard";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    static KlipyService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"ScreenDraw/{App.AppVersion}");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<List<KlipyGifItem>> FetchGifsAsync(
        string apiKey,
        string query = "",
        string customerId = "",
        int page = 1,
        int perPage = 18,
        CancellationToken ct = default)
    {
        var key = (apiKey ?? "").Trim();
        if (string.IsNullOrEmpty(key))
            throw new InvalidOperationException("Missing Klipy API key.");

        var cid = string.IsNullOrWhiteSpace(customerId) ? "screendraw_user" : customerId.Trim();
        var q = (query ?? "").Trim();
        var encodedKey = Uri.EscapeDataString(key);

        string v1Url = string.IsNullOrEmpty(q)
            ? $"{ApiBase}/api/v1/{encodedKey}/gifs/trending?page={page}&per_page={perPage}&customer_id={Uri.EscapeDataString(cid)}"
            : $"{ApiBase}/api/v1/{encodedKey}/gifs/search?page={page}&per_page={perPage}&q={Uri.EscapeDataString(q)}&customer_id={Uri.EscapeDataString(cid)}";

        Exception? lastErr = null;
        try
        {
            using var resp = await Http.GetAsync(v1Url, ct);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new InvalidOperationException($"Invalid Klipy API key (HTTP {(int)resp.StatusCode}). Check your key in Klipy Partner Dashboard.");

            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseKlipyResponse(json);
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            lastErr = ex;
        }

        // Fallback to v2 Tenor-compatible endpoint
        string v2Url = string.IsNullOrEmpty(q)
            ? $"{ApiBase}/v2/featured?key={encodedKey}&limit={perPage}&media_filter=gif,mediumgif,tinygif,nanogif"
            : $"{ApiBase}/v2/search?q={Uri.EscapeDataString(q)}&key={encodedKey}&limit={perPage}&media_filter=gif,mediumgif,tinygif,nanogif";

        try
        {
            using var resp = await Http.GetAsync(v2Url, ct);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new InvalidOperationException($"Invalid Klipy API key (HTTP {(int)resp.StatusCode}). Check your key in Klipy Partner Dashboard.");

            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseKlipyResponse(json);
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch
        {
            throw new InvalidOperationException($"Klipy request failed: {lastErr?.Message}");
        }
    }

    public async Task<byte[]> DownloadBytesAsync(string url, CancellationToken ct = default)
    {
        return await Http.GetByteArrayAsync(url, ct);
    }

    public static List<KlipyGifItem> ParseKlipyResponse(string json)
    {
        var results = new List<KlipyGifItem>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return results;

        JsonElement listEl = default;
        bool found = false;

        if (root.TryGetProperty("data", out var dataNode))
        {
            if (dataNode.ValueKind == JsonValueKind.Object &&
                dataNode.TryGetProperty("data", out var innerData) &&
                innerData.ValueKind == JsonValueKind.Array)
            {
                listEl = innerData;
                found = true;
            }
            else if (dataNode.ValueKind == JsonValueKind.Array)
            {
                listEl = dataNode;
                found = true;
            }
        }
        else if (root.TryGetProperty("results", out var resNode) && resNode.ValueKind == JsonValueKind.Array)
        {
            listEl = resNode;
            found = true;
        }

        if (!found)
            return results;

        (string tier, string fmt)[] previewTiers =
        [
            ("xs", "gif"), ("sm", "gif"), ("md", "gif"),
            ("xs", "webp"), ("sm", "webp"), ("xs", "jpg"), ("sm", "jpg"), ("hd", "gif")
        ];
        (string tier, string fmt)[] fullTiers =
        [
            ("md", "gif"), ("hd", "gif"), ("sm", "gif"), ("xs", "gif"),
            ("md", "webp"), ("hd", "webp"), ("sm", "webp")
        ];

        int idx = 0;
        foreach (var entry in listEl.EnumerateArray())
        {
            idx++;
            if (entry.ValueKind != JsonValueKind.Object) continue;

            string title = GetStringProp(entry, "title")
                ?? GetStringProp(entry, "content_description")
                ?? GetStringProp(entry, "slug")
                ?? "Klipy GIF";
            string id = GetStringProp(entry, "id") ?? GetStringProp(entry, "slug") ?? idx.ToString();

            string previewUrl = "";
            string fullUrl = "";

            if (entry.TryGetProperty("file", out var fileObj) && fileObj.ValueKind == JsonValueKind.Object)
            {
                previewUrl = ExtractV1Url(fileObj, previewTiers);
                fullUrl = ExtractV1Url(fileObj, fullTiers);
            }

            if (string.IsNullOrEmpty(fullUrl) &&
                entry.TryGetProperty("media_formats", out var mf) &&
                mf.ValueKind == JsonValueKind.Object)
            {
                foreach (var k in new[] { "tinygif", "nanogif", "mediumgif", "gif" })
                {
                    if (mf.TryGetProperty(k, out var f) && f.ValueKind == JsonValueKind.Object)
                    {
                        var u = GetStringProp(f, "url");
                        if (!string.IsNullOrEmpty(u)) { previewUrl = u; break; }
                    }
                }
                foreach (var k in new[] { "mediumgif", "gif", "tinygif", "nanogif" })
                {
                    if (mf.TryGetProperty(k, out var f) && f.ValueKind == JsonValueKind.Object)
                    {
                        var u = GetStringProp(f, "url");
                        if (!string.IsNullOrEmpty(u)) { fullUrl = u; break; }
                    }
                }
            }

            if (string.IsNullOrEmpty(previewUrl)) previewUrl = fullUrl;
            if (string.IsNullOrEmpty(fullUrl)) fullUrl = previewUrl;

            if (!string.IsNullOrEmpty(fullUrl))
            {
                results.Add(new KlipyGifItem(id, title, previewUrl, fullUrl));
            }
        }

        return results;
    }

    private static string ExtractV1Url(JsonElement fileObj, (string tier, string fmt)[] candidates)
    {
        foreach (var (tier, fmt) in candidates)
        {
            if (fileObj.TryGetProperty(tier, out var tierObj) &&
                tierObj.ValueKind == JsonValueKind.Object &&
                tierObj.TryGetProperty(fmt, out var fmtObj))
            {
                if (fmtObj.ValueKind == JsonValueKind.Object)
                {
                    var u = GetStringProp(fmtObj, "url");
                    if (!string.IsNullOrEmpty(u)) return u;
                }
                else if (fmtObj.ValueKind == JsonValueKind.String)
                {
                    var u = fmtObj.GetString();
                    if (!string.IsNullOrEmpty(u) && u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        return u;
                }
            }
        }
        return "";
    }

    private static string? GetStringProp(JsonElement obj, string prop)
    {
        if (obj.TryGetProperty(prop, out var el))
        {
            if (el.ValueKind == JsonValueKind.String) return el.GetString();
            if (el.ValueKind == JsonValueKind.Number) return el.GetRawText();
        }
        return null;
    }
}
