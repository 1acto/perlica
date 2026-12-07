using System.Text.Json;
using System.Text.RegularExpressions;

namespace Perlica.Core;

/// <summary>
/// Cover art without an API key. Steam games use their app id; games added by hand are looked up by name
/// with Steam's public store search (store.steampowered.com/api/storesearch), which needs no key.
/// </summary>
public static partial class CoverFinder
{
    /// <summary>Portrait cover first, then the landscape header that every Steam app has.</summary>
    public static IEnumerable<string> CdnUrls(string appId)
    {
        yield return $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg";
        yield return $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
        yield return $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg";
    }

    private static readonly HashSet<string> GenericFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "bin64", "binaries", "win64", "win32", "x64", "x86", "game", "games", "retail", "shipping", "client", "release",
    };

    /// <summary>A searchable title for a game added by hand: the nearest non-generic folder name, else the exe name.</summary>
    public static string GuessTitle(string exePath)
    {
        var dir = Path.GetDirectoryName(exePath);
        while (!string.IsNullOrEmpty(dir))
        {
            var name = Path.GetFileName(dir);
            if (!string.IsNullOrEmpty(name) && !GenericFolders.Contains(name) && !name.EndsWith(':')) return Tidy(name);
            dir = Path.GetDirectoryName(dir);
        }
        return Tidy(Path.GetFileNameWithoutExtension(exePath));
    }

    private static string Tidy(string name)
    {
        name = name.Replace('_', ' ').Replace('-', ' ');
        name = CamelGap().Replace(name, "$1 $2");
        return Spaces().Replace(name, " ").Trim();
    }

    public static async Task<string?> FindSteamAppIdAsync(HttpClient http, string title, CancellationToken ct = default)
    {
        var url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(title)}&l=english&cc=US";
        using var response = await http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return PickBest(doc.RootElement, title);
    }

    internal static string? PickBest(JsonElement root, string title)
    {
        if (!root.TryGetProperty("items", out var items) || items.GetArrayLength() == 0) return null;
        var wanted = Normalize(title);
        var hits = items.EnumerateArray()
            .Select(i => (Id: i.GetProperty("id").GetRawText().Trim('"'),
                          Name: i.TryGetProperty("name", out var n) ? n.GetString() ?? "" : ""))
            .ToList();

        // 1. exact title  2. a close title that isn't a soundtrack, DLC or demo  3. a single result
        var exact = hits.FirstOrDefault(h => Normalize(h.Name) == wanted);
        if (exact.Id is not null) return exact.Id;
        var close = hits.FirstOrDefault(h =>
        {
            var have = Normalize(h.Name);
            return !Extras.IsMatch(h.Name) && (have.StartsWith(wanted, StringComparison.Ordinal) || wanted.StartsWith(have, StringComparison.Ordinal));
        });
        if (close.Id is not null) return close.Id;
        return hits.Count == 1 && !Extras.IsMatch(hits[0].Name) ? hits[0].Id : null;
    }

    private static readonly Regex Extras = new(@"\b(soundtrack|ost|dlc|demo|artbook|season pass|expansion|pack|playtest|bundle)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string Normalize(string s) => NonWord().Replace(s.ToLowerInvariant(), "");

    [GeneratedRegex("([a-z])([A-Z])")] private static partial Regex CamelGap();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[^a-z0-9]")] private static partial Regex NonWord();
}
