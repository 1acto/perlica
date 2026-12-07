using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Perlica.Core;

/// <summary>Finds installed Steam games through libraryfolders.vdf and appmanifest_*.acf.</summary>
public static partial class SteamScanner
{
    private static readonly HashSet<string> IgnoredAppIds = ["228980", "1070560", "1391110", "1628350", "1493710", "2180100"];

    [SupportedOSPlatform("windows")]
    public static string? FindSteamPath()
    {
        var path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                   ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        path = path?.Replace('/', '\\');
        return path is not null && Directory.Exists(path) ? path : null;
    }

    public static IReadOnlyList<string> LibraryFolders(string steamPath)
    {
        var result = new List<string> { steamPath };
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            foreach (Match m in PathRegex().Matches(File.ReadAllText(vdf)))
            {
                var p = m.Groups[1].Value.Replace(@"\\", @"\");
                if (Directory.Exists(p) && !result.Contains(p, StringComparer.OrdinalIgnoreCase)) result.Add(p);
            }
        }
        return result;
    }

    public static IEnumerable<GameEntry> Scan(string steamPath)
    {
        foreach (var library in LibraryFolders(steamPath))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var game = ParseManifest(acf, library);
                if (game is not null) yield return game;
            }
        }
    }

    internal static GameEntry? ParseManifest(string acfPath, string library)
    {
        string text;
        try { text = File.ReadAllText(acfPath); } catch (IOException) { return null; }
        var appId = Field(text, "appid");
        var name = Field(text, "name");
        var installDir = Field(text, "installdir");
        if (appId is null || name is null || installDir is null || IgnoredAppIds.Contains(appId)) return null;
        if (name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase)) return null;

        var root = Path.Combine(library, "steamapps", "common", installDir);
        if (!Directory.Exists(root)) return null;
        var exe = ExeLocator.FindMainExe(root);
        return new GameEntry
        {
            Id = "steam:" + appId,
            Name = name,
            SteamAppId = appId,
            Source = GameSource.Steam,
            InstallRoot = root,
            ExePath = exe,
            ExeDirectory = exe is null ? root : Path.GetDirectoryName(exe)!,
        };
    }

    private static string? Field(string text, string key)
    {
        var m = Regex.Match(text, $"\"{key}\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex PathRegex();
}

/// <summary>Guesses which exe in a game folder is the real game (where OptiScaler must go).</summary>
public static class ExeLocator
{
    private static readonly string[] Excluded =
    [
        "unins", "crash", "redist", "vcredist", "vc_redist", "dxsetup", "dotnet", "setup", "install",
        "unitycrashhandler", "easyanticheat", "beservice", "start_protected_game", "report", "helper",
        "launcher", "updater", "cefprocess", "browser", "webhelper", "touchup", "prereq", "ue4prereq", "physx",
        "webview", "msedge", "chrome", "electron", "tracing", "notification", "createdump", "hpatch", "patch",
        "dump", "service", "overlay", "steamerrorreporter", "python", "node", "7z", "unpack",
    ];

    // folders that hold tools or embedded browsers, never the game
    private static readonly string[] ExcludedFolders =
    [
        "_commonredist", "redist", "engine\\", "webview", "cef", "chromium", "electron", "tools\\", "support\\", "directx",
    ];

    /// <summary>Under this size an exe outside an engine's Win64 folder is almost never the game itself.</summary>
    private const long MinGameExeBytes = 8L * 1024 * 1024;

    /// <summary>
    /// The game's main exe, or null when nothing looks like one (for example when the Steam folder only
    /// holds a launcher and the game lives elsewhere). Null is better than a wrong guess:
    /// OptiScaler placed next to the wrong exe silently does nothing, or breaks the launcher.
    /// </summary>
    /// <summary>False for helper programs (WebView, launchers, crash reporters…) that OptiScaler must not sit next to.</summary>
    public static bool LooksLikeGame(string exePath)
    {
        var name = Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();
        var path = exePath.ToLowerInvariant();
        return !Excluded.Any(name.Contains) && !ExcludedFolders.Any(f => path.Contains("\\" + f));
    }

    public static string? FindMainExe(string root)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(root, "*.exe", new EnumerationOptions
            { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true }).ToList();
        }
        catch (IOException) { return null; }

        string? best = null;
        double bestScore = double.MinValue;
        foreach (var file in files)
        {
            var name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            var rel = Path.GetRelativePath(root, file).ToLowerInvariant();
            if (Excluded.Any(name.Contains) || ExcludedFolders.Any(rel.Contains)) continue;

            long size;
            try { size = new FileInfo(file).Length; } catch (IOException) { continue; }
            var engineExe = rel.Contains(@"binaries\win64\") || name.EndsWith("-win64-shipping", StringComparison.Ordinal);
            if (!engineExe && size < MinGameExeBytes) continue;

            double score = 0;
            if (rel.Contains(@"binaries\win64\")) score += 50;
            if (name.EndsWith("-win64-shipping", StringComparison.Ordinal)) score += 60;
            if (rel.Contains(@"bin\x64\") || rel.Contains(@"bin64\")) score += 20;
            score -= rel.Count(c => c == '\\') * 3;
            score += Math.Log10(Math.Max(1, size)) * 4;

            if (score > bestScore) { bestScore = score; best = file; }
        }
        return best;
    }
}
