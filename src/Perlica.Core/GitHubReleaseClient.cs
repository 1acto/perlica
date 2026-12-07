using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Perlica.Core;

public sealed record ReleaseList(
    IReadOnlyList<ReleaseInfo> Releases,
    DateTimeOffset CheckedAt,
    bool FromCache,
    DateTimeOffset? RateLimitedUntil);

public sealed class RateLimitException(DateTimeOffset? resetAt)
    : Exception("GitHub's request limit was reached.")
{
    public DateTimeOffset? ResetAt { get; } = resetAt;
}

/// <summary>
/// Reads OptiScaler releases from GitHub without signing in.
/// Stable: optiscaler/OptiScaler (non-prerelease). Nightly: optiscaler/OptiScaler-nightly (nightly-YYYYMMDD).
/// Responses are cached on disk for an hour and revalidated with ETags.
/// </summary>
public sealed class GitHubReleaseClient
{
    public const string StableRepo = "optiscaler/OptiScaler";
    public const string NightlyRepo = "optiscaler/OptiScaler-nightly";
    public static readonly TimeSpan CacheFor = TimeSpan.FromHours(1);

    private readonly HttpClient _http;
    private readonly string _cacheDir;
    private readonly TimeProvider _time;

    public GitHubReleaseClient(HttpClient http, string cacheDir, TimeProvider? time = null)
    {
        _http = http;
        _cacheDir = cacheDir;
        _time = time ?? TimeProvider.System;
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Perlica", "0.1"));
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<ReleaseList> GetReleasesAsync(Channel channel, bool force = false, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_cacheDir);
        var cachePath = Path.Combine(_cacheDir, $"releases-{channel.ToString().ToLowerInvariant()}.json");
        var cached = ReadCache(cachePath);
        var now = _time.GetUtcNow();

        if (!force && cached is not null && now - cached.CheckedAt < CacheFor)
            return new ReleaseList(ParseReleases(cached.Body, channel), cached.CheckedAt, true, null);

        var repo = channel == Channel.Stable ? StableRepo : NightlyRepo;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases?per_page=40");
        if (cached?.ETag is { } etag) request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(etag));

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (HttpRequestException) when (cached is not null)
        {
            return new ReleaseList(ParseReleases(cached.Body, channel), cached.CheckedAt, true, null);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotModified && cached is not null)
            {
                WriteCache(cachePath, cached with { CheckedAt = now });
                return new ReleaseList(ParseReleases(cached.Body, channel), now, true, null);
            }

            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                var reset = ReadReset(response);
                if (cached is not null) return new ReleaseList(ParseReleases(cached.Body, channel), cached.CheckedAt, true, reset);
                throw new RateLimitException(reset);
            }

            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync(ct);
            WriteCache(cachePath, new CacheEntry(response.Headers.ETag?.ToString(), now, body));
            return new ReleaseList(ParseReleases(body, channel), now, false, null);
        }
    }

    internal static IReadOnlyList<ReleaseInfo> ParseReleases(string json, Channel channel)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<ReleaseInfo>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var draft) && draft.GetBoolean()) continue;
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            var prerelease = r.TryGetProperty("prerelease", out var pre) && pre.GetBoolean();

            if (channel == Channel.Stable && prerelease) continue;
            if (channel == Channel.Nightly && !tag.StartsWith("nightly-", StringComparison.OrdinalIgnoreCase)) continue;

            var asset = PickAsset(r);
            if (asset is null) continue;

            list.Add(new ReleaseInfo(
                tag,
                channel,
                r.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String ? p.GetDateTimeOffset() : DateTimeOffset.MinValue,
                asset.Value.GetProperty("name").GetString()!,
                asset.Value.GetProperty("browser_download_url").GetString()!,
                asset.Value.TryGetProperty("size", out var size) ? size.GetInt64() : 0,
                ReadDigest(asset.Value),
                r.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "",
                r.TryGetProperty("html_url", out var url) ? url.GetString() ?? "" : ""));
        }
        return list.OrderByDescending(x => x.PublishedAt).ToList();
    }

    private static JsonElement? PickAsset(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets)) return null;
        JsonElement? best = null;
        var bestScore = int.MinValue;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            var lower = name.ToLowerInvariant();
            int score;
            if (lower.EndsWith(".7z", StringComparison.Ordinal)) score = 20;
            else if (lower.EndsWith(".zip", StringComparison.Ordinal)) score = 10;
            else continue;
            if (lower.Contains("optiscaler")) score += 5;
            if (lower.Contains("pdb") || lower.Contains("debug") || lower.Contains("symbol") || lower.Contains("source")) score -= 50;
            if (score > bestScore) { best = a; bestScore = score; }
        }
        return bestScore > 0 ? best : null;
    }

    private static string? ReadDigest(JsonElement asset)
    {
        if (!asset.TryGetProperty("digest", out var d) || d.ValueKind != JsonValueKind.String) return null;
        var value = d.GetString();
        return value is not null && value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? value["sha256:".Length..].ToLowerInvariant()
            : null;
    }

    private static DateTimeOffset? ReadReset(HttpResponseMessage response) =>
        response.Headers.TryGetValues("x-ratelimit-reset", out var values) && long.TryParse(values.FirstOrDefault(), out var epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : null;

    private sealed record CacheEntry(string? ETag, DateTimeOffset CheckedAt, string Body);

    private static CacheEntry? ReadCache(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<CacheEntry>(File.ReadAllText(path)) : null; }
        catch (JsonException) { return null; }
    }

    private static void WriteCache(string path, CacheEntry entry) =>
        File.WriteAllText(path, JsonSerializer.Serialize(entry));
}
