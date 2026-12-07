using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perlica.Core;

public static class AppPaths
{
    /// <summary>PERLICA_DATA moves all app data (for tests and portable use).</summary>
    public static string Root { get; } = Environment.GetEnvironmentVariable("PERLICA_DATA") is { Length: > 0 } data
        ? data
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Perlica");

    /// <summary>PERLICA_VERSIONS shares a download cache between data folders.</summary>
    public static string Versions => Environment.GetEnvironmentVariable("PERLICA_VERSIONS") is { Length: > 0 } v
        ? v
        : Path.Combine(Root, "versions");

    /// <summary>PERLICA_NO_STEAM=1 skips the Steam scan (sandboxed tests use fake games only).</summary>
    public static bool NoSteam => Environment.GetEnvironmentVariable("PERLICA_NO_STEAM") == "1";

    /// <summary>PERLICA_BACKGROUND=1 opens the window without taking focus, behind other windows.</summary>
    public static bool Background => Environment.GetEnvironmentVariable("PERLICA_BACKGROUND") == "1";
    public static string Cache => Path.Combine(Root, "cache");
    public static string Library => Path.Combine(Root, "library.json");
    public static string Settings => Path.Combine(Root, "settings.json");
}

public sealed class AppSettings
{
    public Channel DefaultChannel { get; set; } = Channel.Stable;
    public string DefaultProxy { get; set; } = ProxyNames.Default;
    public bool CheckOnLaunch { get; set; } = true;
    public bool CheckPerlicaUpdates { get; set; } = true;
    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";
    public bool AcceptedDisclaimer { get; set; }
    public bool TourDone { get; set; }
    /// <summary>"Acrylic" (see-through, blurred) or "Mica" (tinted by the wallpaper).</summary>
    public string Backdrop { get; set; } = "Acrylic";
    /// <summary>0–100. How much of what's behind the window shows through the see-through style.</summary>
    public int Transparency { get; set; } = 85;
    /// <summary>Look up covers for games added by hand on Steam's public store search.</summary>
    public bool FindCoversOnline { get; set; } = true;
    /// <summary>The settings editor opens in Advanced view (every key) instead of Basic.</summary>
    public bool ConfigAdvanced { get; set; }

    public static AppSettings Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), ManifestStore.Json) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, ManifestStore.Json));
    }
}

/// <summary>The list of games (path + name only). Per-game install data lives in each game's manifest.</summary>
public sealed class LibraryStore(string path)
{
    private sealed class Data
    {
        public List<GameEntry> Games { get; set; } = [];
        /// <summary>Scanned games the user removed; rescans won't add them back.</summary>
        public List<string> Hidden { get; set; } = [];
    }

    private Data _data = new();

    public IReadOnlyList<GameEntry> Games => _data.Games;

    public void Load()
    {
        try
        {
            _data = File.Exists(path)
                ? JsonSerializer.Deserialize<Data>(File.ReadAllText(path), ManifestStore.Json) ?? new()
                : new();
        }
        catch (JsonException) { _data = new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_data, ManifestStore.Json));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Adds newly found games and refreshes paths of known ones. Returns how many were new.</summary>
    public int MergeScan(IEnumerable<GameEntry> scanned)
    {
        var added = 0;
        foreach (var game in scanned)
        {
            if (_data.Hidden.Contains(game.Id)) continue;
            var existing = _data.Games.FirstOrDefault(g => g.Id == game.Id);
            if (existing is null) { _data.Games.Add(game); added++; continue; }
            existing.Name = game.Name;
            existing.InstallRoot = game.InstallRoot;
            // keep an exe the user chose; never move a game that has OptiScaler installed by Perlica
            // (its files and manifest live in the current folder)
            var chosen = existing.ExeChosen && existing.ExePath is not null && File.Exists(existing.ExePath);
            var installedHere = File.Exists(Path.Combine(existing.ExeDirectory, ManifestStore.FolderName, ManifestStore.FileName));
            if (!chosen && !installedHere)
            {
                existing.ExePath = game.ExePath;
                existing.ExeDirectory = game.ExeDirectory;
            }
        }
        return added;
    }

    /// <summary>Adds a game from its exe. Returns the existing entry if that folder is already known.</summary>
    public (GameEntry Game, bool Added) AddManual(string exePath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(exePath))!;
        var existing = _data.Games.FirstOrDefault(g => string.Equals(g.ExeDirectory, dir, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return (existing, false);

        var game = new GameEntry
        {
            Id = "manual:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(dir.ToLowerInvariant())))[..16],
            Name = CoverFinder.GuessTitle(exePath),
            ExePath = exePath,
            ExeDirectory = dir,
            InstallRoot = dir,
            Source = GameSource.Manual,
            ExeChosen = true,
        };
        _data.Hidden.Remove(game.Id);
        _data.Games.Add(game);
        return (game, true);
    }

    /// <summary>Points a game at the exe the user picked. OptiScaler must not be installed by Perlica at the old place.</summary>
    public void SetExe(string id, string exePath)
    {
        var game = _data.Games.First(g => g.Id == id);
        if (File.Exists(Path.Combine(game.ExeDirectory, ManifestStore.FolderName, ManifestStore.FileName)))
            throw new InvalidOperationException("Uninstall OptiScaler before choosing another .exe.");
        game.ExePath = Path.GetFullPath(exePath);
        game.ExeDirectory = Path.GetDirectoryName(game.ExePath)!;
        game.ExeChosen = true;
    }

    /// <summary>
    /// Points a game at a folder the user picked. The game exe in it is found if possible; without one the folder
    /// is still used, because the user said so (e.g. a launcher that hasn't finished installing the game).
    /// </summary>
    public void SetFolder(string id, string folder)
    {
        var game = _data.Games.First(g => g.Id == id);
        if (File.Exists(Path.Combine(game.ExeDirectory, ManifestStore.FolderName, ManifestStore.FileName)))
            throw new InvalidOperationException("Uninstall OptiScaler before choosing another folder.");
        var exe = ExeLocator.FindMainExe(folder);
        game.ExePath = exe;
        game.ExeDirectory = exe is null ? Path.GetFullPath(folder) : Path.GetDirectoryName(exe)!;
        game.ExeChosen = true;
    }

    public void Remove(string id)
    {
        _data.Games.RemoveAll(g => g.Id == id);
        if (id.StartsWith("steam:", StringComparison.Ordinal) && !_data.Hidden.Contains(id)) _data.Hidden.Add(id);
    }
}
