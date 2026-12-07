using System.IO.Abstractions;

namespace Perlica.Core;

public enum FileCheck { Ok, Edited, Modified, Missing }

public sealed record FileStatus(string Path, FileCheck Check, bool IsBackup = false);

public sealed record GameStatus(
    GameState State,
    InstallManifest? Manifest,
    IReadOnlyList<FileStatus> Files,
    IReadOnlyList<string> AntiCheat)
{
    /// <summary>False when the folder is protected (e.g. Program Files) and changes need administrator rights.</summary>
    public bool CanWrite { get; init; } = true;

    public int MissingCount => Files.Count(f => f.Check == FileCheck.Missing);
    public int ModifiedCount => Files.Count(f => f.Check == FileCheck.Modified);
}

/// <summary>Works out a game's state from its folder and the manifest.</summary>
public sealed class GameInspector(IFileSystem fs)
{
    private readonly Installer _installer = new(fs);

    private static readonly (string Name, string[] Markers)[] AntiCheats =
    [
        ("EasyAntiCheat", ["EasyAntiCheat", "EasyAntiCheat_EOS", "start_protected_game.exe", "EasyAntiCheat_EOS_Setup.exe", "EasyAntiCheat_Setup.exe"]),
        ("BattlEye", ["BattlEye", "BEService.exe", "BEService_x64.exe"]),
        ("Vanguard", ["vgc.exe", "vgk.sys"]),
        ("nProtect GameGuard", ["GameGuard"]),
        ("XIGNCODE3", ["XIGNCODE", "x3.xem"]),
        ("Denuvo Anti-Cheat", ["denuvo-anti-cheat", "DenuvoAntiCheat"]),
    ];

    public GameStatus Inspect(GameEntry game, IReadOnlyDictionary<Channel, ReleaseInfo>? latest = null)
    {
        var antiCheat = DetectAntiCheat(string.IsNullOrEmpty(game.InstallRoot) ? game.ExeDirectory : game.InstallRoot);
        var canWrite = CanWrite(game.ExeDirectory);
        var manifest = _installer.Store.Load(game.ExeDirectory);
        if (manifest is null)
        {
            var state = _installer.IsUnmanaged(game.ExeDirectory) ? GameState.Unmanaged : GameState.NotInstalled;
            return new GameStatus(state, null, [], antiCheat) { CanWrite = canWrite };
        }

        var files = Verify(game.ExeDirectory, manifest);
        GameState result;
        if (files.Any(f => f.Check == FileCheck.Missing)) result = GameState.Broken;
        else if (files.Any(f => f.Check == FileCheck.Modified)) result = GameState.Modified;
        else if (!manifest.Pinned && latest is not null && latest.TryGetValue(manifest.Channel, out var newest) && IsNewer(newest, manifest))
            result = GameState.UpdateAvailable;
        else result = GameState.Installed;

        return new GameStatus(result, manifest, files, antiCheat) { CanWrite = canWrite };
    }

    /// <summary>Tries to create and delete a small file. Cheap, and the only reliable check on Windows.</summary>
    public bool CanWrite(string dir)
    {
        if (!fs.Directory.Exists(dir)) return false;
        var probe = fs.Path.Combine(dir, ".perlica-write-test-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            fs.File.WriteAllText(probe, "");
            fs.File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public IReadOnlyList<FileStatus> Verify(string gameDir, InstallManifest manifest)
    {
        var list = new List<FileStatus>();
        foreach (var file in manifest.Files)
        {
            var path = fs.Path.Combine(gameDir, file.Path);
            FileCheck check;
            if (!fs.File.Exists(path)) check = FileCheck.Missing;
            else if (_installer.Hash(path) == file.Sha256) check = FileCheck.Ok;
            else check = file.Path.Equals(Installer.IniName, StringComparison.OrdinalIgnoreCase) ? FileCheck.Edited : FileCheck.Modified;
            list.Add(new FileStatus(file.Path, check));
        }
        foreach (var b in manifest.Backups)
            list.Add(new FileStatus(b.Path, fs.File.Exists(fs.Path.Combine(gameDir, b.BackupPath)) ? FileCheck.Ok : FileCheck.Missing, IsBackup: true));
        return list;
    }

    public IReadOnlyList<string> DetectAntiCheat(string root)
    {
        if (!fs.Directory.Exists(root)) return [];
        var found = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var entry in fs.Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions
            { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true }))
                names.Add(fs.Path.GetFileName(entry));
        }
        catch (IOException) { /* partial scan is fine for a warning */ }
        foreach (var (name, markers) in AntiCheats)
            if (markers.Any(names.Contains)) found.Add(name);
        return found;
    }

    /// <summary>Stable tags compare by version number; nightly tags by date. Different channels never count as an update.</summary>
    private static bool IsNewer(ReleaseInfo candidate, InstallManifest installed)
    {
        if (candidate.Channel != installed.Channel) return false;
        return ReleaseOrder.Compare(candidate.Tag, installed.Tag) > 0;
    }
}

public static class ReleaseOrder
{
    /// <summary>Compares "v0.9.5" style or "nightly-20261206" style tags. Unknown formats compare as text.</summary>
    public static int Compare(string a, string b)
    {
        var va = Parse(a);
        var vb = Parse(b);
        if (va is not null && vb is not null)
        {
            for (var i = 0; i < Math.Max(va.Length, vb.Length); i++)
            {
                var x = i < va.Length ? va[i] : 0;
                var y = i < vb.Length ? vb[i] : 0;
                if (x != y) return x.CompareTo(y);
            }
            return string.CompareOrdinal(a, b);
        }
        return string.CompareOrdinal(a, b);
    }

    private static long[]? Parse(string tag)
    {
        var t = tag.Trim().TrimStart('v', 'V');
        if (t.StartsWith("nightly-", StringComparison.OrdinalIgnoreCase)) t = t["nightly-".Length..];
        var digits = new string(t.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
        if (digits.Length == 0) return null;
        return digits.Split('.', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToArray();
    }
}
