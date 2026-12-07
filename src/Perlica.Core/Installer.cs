using System.IO.Abstractions;
using System.Security.Cryptography;

namespace Perlica.Core;

public enum ConflictResolution { Fail, BackupAndReplace }

public sealed class ConflictException(IReadOnlyList<string> paths)
    : Exception($"These files already exist: {string.Join(", ", paths)}")
{
    public IReadOnlyList<string> Paths { get; } = paths;
}

public sealed class UnmanagedInstallException()
    : Exception("OptiScaler was installed in this folder without Perlica. Remove it manually first.");

public sealed record InstallResult(
    ReleaseInfo Release,
    string ProxyName,
    int FilesAdded,
    int FilesBackedUp,
    IniMergeReport? IniReport);

public sealed record UninstallResult(int FilesRemoved, int FilesRestored, string? KeptIniCopy);

/// <summary>
/// Puts OptiScaler into a game folder and takes it out again, recording everything in the manifest.
/// Every public method is all-or-nothing: on any failure the folder is rolled back.
/// </summary>
public sealed class Installer(IFileSystem fs, TimeProvider? time = null)
{
    public const string IniName = "OptiScaler.ini";
    public const string DllName = "OptiScaler.dll";

    private static readonly string[] SkippedExtensions = [".bat", ".sh", ".cmd", ".ps1"];

    private readonly ManifestStore _store = new(fs);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public ManifestStore Store => _store;

    /// <summary>OptiScaler files exist but no manifest: someone installed it by hand.</summary>
    public bool IsUnmanaged(string gameDir) =>
        _store.Load(gameDir) is null &&
        (fs.File.Exists(fs.Path.Combine(gameDir, IniName)) || fs.File.Exists(fs.Path.Combine(gameDir, DllName)));

    /// <summary>Files the install would overwrite that Perlica does not own.</summary>
    public IReadOnlyList<string> FindConflicts(string gameDir, string extractedDir, string proxyName, IReadOnlyCollection<string>? skip = null)
    {
        var owned = _store.Load(gameDir)?.Files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        return BuildPlan(extractedDir, proxyName, skip)
            .Where(p => !owned.Contains(p.Dest) && fs.File.Exists(fs.Path.Combine(gameDir, p.Dest)))
            .Select(p => p.Dest)
            .ToList();
    }

    public InstallResult Install(string gameDir, ReleaseInfo release, string extractedDir, string proxyName,
        ConflictResolution onConflict = ConflictResolution.Fail, IReadOnlyCollection<string>? skip = null)
    {
        if (_store.Load(gameDir) is not null) throw new InvalidOperationException("OptiScaler is already installed here.");
        if (IsUnmanaged(gameDir)) throw new UnmanagedInstallException();

        using var tx = new FileTransaction(fs, gameDir);
        var manifest = NewManifest(release, proxyName);
        manifest.Skipped = [.. skip ?? []];
        var added = Place(tx, gameDir, extractedDir, manifest, onConflict, allowedConflicts: null);
        manifest.History.Add(new HistoryEntry { At = _time.GetUtcNow(), Action = "Installed", ToTag = release.Tag, ToChannel = release.Channel });
        SaveManifest(tx, gameDir, manifest);
        tx.Commit();
        return new InstallResult(release, proxyName, added, manifest.Backups.Count, null);
    }

    /// <summary>Replaces the installed version with another, keeping the user's ini edits.</summary>
    /// <param name="skip">Optional components to leave out; null keeps the current choice.</param>
    public InstallResult Switch(string gameDir, ReleaseInfo release, string extractedDir, string? proxyName = null, string action = "Switched",
        IReadOnlyCollection<string>? skip = null)
    {
        var old = _store.Load(gameDir) ?? throw new InvalidOperationException("OptiScaler is not installed here.");
        proxyName ??= old.ProxyName;

        var iniPath = fs.Path.Combine(gameDir, IniName);
        var oldIni = fs.File.Exists(iniPath) ? fs.File.ReadAllText(iniPath) : null;
        var oldDefaultPath = fs.Path.Combine(_store.FolderFor(gameDir), ManifestStore.DefaultIniName);
        var oldDefault = fs.File.Exists(oldDefaultPath) ? fs.File.ReadAllText(oldDefaultPath) : null;
        var restoredOriginals = old.Backups.Select(b => b.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var tx = new FileTransaction(fs, gameDir);
        Remove(tx, gameDir, old);

        var manifest = NewManifest(release, proxyName);
        manifest.Pinned = old.Pinned;
        manifest.Skipped = [.. skip ?? old.Skipped];
        manifest.History = old.History;
        var added = Place(tx, gameDir, extractedDir, manifest, ConflictResolution.Fail, restoredOriginals);

        IniMergeReport? report = null;
        var newIniSource = fs.Path.Combine(FindPayloadRoot(extractedDir), IniName);
        if (oldIni is not null && fs.File.Exists(newIniSource))
        {
            var newDefault = fs.File.ReadAllText(newIniSource);
            var (text, r) = IniMerger.Merge(oldDefault, oldIni, newDefault);

            // bring back edits an earlier switch set aside, if this version has those keys again
            var available = IniMerger.Parse(newDefault);
            var restored = new List<IniKey>();
            var stillAside = new List<SetAsideSetting>();
            foreach (var s in old.SetAside)
            {
                var key = new IniKey(s.Section, s.Key);
                if (available.ContainsKey(key) && !r.Kept.Contains(key))
                {
                    text = IniMerger.SetValue(text, s.Section, s.Key, s.Value);
                    restored.Add(key);
                }
                else stillAside.Add(s);
            }
            manifest.SetAside = stillAside
                .Concat(r.Dropped.Select(d => new SetAsideSetting { Section = d.Key.Section, Key = d.Key.Key, Value = d.Value }))
                .GroupBy(s => (s.Section.ToLowerInvariant(), s.Key.ToLowerInvariant()))
                .Select(g => g.Last())
                .ToList();

            tx.WriteAllText(iniPath, text);
            report = r with { Restored = restored };
        }
        else manifest.SetAside = old.SetAside;

        manifest.History.Add(new HistoryEntry
        {
            At = _time.GetUtcNow(),
            Action = action,
            FromTag = old.Tag,
            FromChannel = old.Channel,
            ToTag = release.Tag,
            ToChannel = release.Channel,
        });
        SaveManifest(tx, gameDir, manifest);
        tx.Commit();
        return new InstallResult(release, proxyName, added, manifest.Backups.Count, report);
    }

    /// <summary>Puts any changed or missing files back, leaving OptiScaler.ini alone.</summary>
    public int Repair(string gameDir, string extractedDir)
    {
        var manifest = _store.Load(gameDir) ?? throw new InvalidOperationException("OptiScaler is not installed here.");
        var root = FindPayloadRoot(extractedDir);
        using var tx = new FileTransaction(fs, gameDir);
        var repaired = 0;
        foreach (var file in manifest.Files)
        {
            if (file.Path.Equals(IniName, StringComparison.OrdinalIgnoreCase)) continue;
            var dest = fs.Path.Combine(gameDir, file.Path);
            if (fs.File.Exists(dest) && Hash(dest) == file.Sha256) continue;
            var src = fs.Path.Combine(root, file.SourcePath ?? file.Path);
            if (!fs.File.Exists(src)) throw new FileNotFoundException("The cached release is missing a file.", src);
            tx.Copy(src, dest);
            repaired++;
        }
        tx.Commit();
        return repaired;
    }

    public UninstallResult Uninstall(string gameDir, bool keepIniCopy = false)
    {
        var manifest = _store.Load(gameDir) ?? throw new InvalidOperationException("OptiScaler is not installed here.");
        using var tx = new FileTransaction(fs, gameDir);

        string? keptCopy = null;
        var iniPath = fs.Path.Combine(gameDir, IniName);
        if (keepIniCopy && fs.File.Exists(iniPath))
        {
            keptCopy = fs.Path.Combine(_store.FolderFor(gameDir), "OptiScaler.ini.bak");
            tx.WriteAllText(keptCopy, fs.File.ReadAllText(iniPath));
        }

        var removed = Remove(tx, gameDir, manifest);
        tx.Delete(_store.PathFor(gameDir));
        tx.Delete(fs.Path.Combine(_store.FolderFor(gameDir), ManifestStore.DefaultIniName));
        if (!keepIniCopy) tx.DeleteDirectoryIfEmpty(_store.FolderFor(gameDir));
        tx.Commit();
        return new UninstallResult(removed, manifest.Backups.Count, keptCopy);
    }

    /// <summary>The version this game ran before the current one, if any.</summary>
    public static (string Tag, Channel Channel)? RollbackTarget(InstallManifest manifest)
    {
        var entry = manifest.History.LastOrDefault(h => h.ToTag == manifest.Tag && h.FromTag is not null);
        return entry is { FromTag: not null, FromChannel: not null } ? (entry.FromTag, entry.FromChannel.Value) : null;
    }

    public void SetPinned(string gameDir, bool pinned)
    {
        var manifest = _store.Load(gameDir) ?? throw new InvalidOperationException("OptiScaler is not installed here.");
        manifest.Pinned = pinned;
        _store.Save(gameDir, manifest);
    }

    // ---- internals ---------------------------------------------------------------------------

    internal sealed record PlanItem(string Source, string SourceRelative, string Dest);

    /// <summary>Where each release file would go in the game folder, without the skipped components.</summary>
    public IReadOnlyList<string> PlannedFiles(string extractedDir, string proxyName, IReadOnlyCollection<string>? skip = null) =>
        BuildPlan(extractedDir, proxyName, skip).Select(p => p.Dest).ToList();

    /// <summary>The optional components this release ships, so a choice is only offered when it means something.</summary>
    public IReadOnlyList<OptionalComponent> ComponentsIn(string extractedDir) =>
        BuildPlan(extractedDir, ProxyNames.Default)
            .Select(p => Components.ForFile(p.SourceRelative))
            .OfType<OptionalComponent>()
            .Distinct()
            .ToList();

    internal IReadOnlyList<PlanItem> BuildPlan(string extractedDir, string proxyName, IReadOnlyCollection<string>? skip = null)
    {
        if (!ProxyNames.IsValid(proxyName)) throw new ArgumentException($"Unsupported proxy name: {proxyName}", nameof(proxyName));
        var root = FindPayloadRoot(extractedDir);
        var items = new List<PlanItem>();
        foreach (var file in fs.Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = fs.Path.GetRelativePath(root, file);
            if (SkippedExtensions.Contains(fs.Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;
            // release notes like "!! EXTRACT ALL FILES TO GAME FOLDER !!" are for people unzipping by hand
            if (fs.Path.GetFileName(file).StartsWith("!!", StringComparison.Ordinal)) continue;
            if (skip is { Count: > 0 } && Components.ForFile(rel) is { } c && skip.Contains(c.Id, StringComparer.OrdinalIgnoreCase)) continue;
            var dest = rel.Equals(DllName, StringComparison.OrdinalIgnoreCase) ? proxyName : rel;
            items.Add(new PlanItem(file, rel, dest));
        }
        if (!items.Any(i => i.SourceRelative.Equals(DllName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The release does not contain OptiScaler.dll.");
        return items;
    }

    /// <summary>The folder inside the extracted archive that holds OptiScaler.dll.</summary>
    internal string FindPayloadRoot(string extractedDir)
    {
        if (fs.File.Exists(fs.Path.Combine(extractedDir, DllName))) return extractedDir;
        var found = fs.Directory.EnumerateFiles(extractedDir, DllName, SearchOption.AllDirectories)
            .OrderBy(p => p.Count(c => c is '\\' or '/'))
            .FirstOrDefault();
        return found is null ? extractedDir : fs.Path.GetDirectoryName(found)!;
    }

    private int Place(FileTransaction tx, string gameDir, string extractedDir, InstallManifest manifest,
        ConflictResolution onConflict, ISet<string>? allowedConflicts)
    {
        var plan = BuildPlan(extractedDir, manifest.ProxyName, manifest.Skipped);
        var conflicts = plan.Where(p => fs.File.Exists(fs.Path.Combine(gameDir, p.Dest))).Select(p => p.Dest).ToList();
        var mustBackUp = onConflict == ConflictResolution.BackupAndReplace
            ? conflicts
            : conflicts.Where(c => allowedConflicts?.Contains(c) == true).ToList();
        var blocked = conflicts.Except(mustBackUp, StringComparer.OrdinalIgnoreCase).ToList();
        if (blocked.Count > 0) throw new ConflictException(blocked);

        var perlicaDir = _store.FolderFor(gameDir);
        foreach (var rel in mustBackUp)
        {
            var backupRel = fs.Path.Combine(ManifestStore.FolderName, "backup", rel);
            tx.Move(fs.Path.Combine(gameDir, rel), fs.Path.Combine(gameDir, backupRel));
            manifest.Backups.Add(new BackupEntry { Path = rel, BackupPath = backupRel });
        }

        foreach (var dir in plan.Select(p => fs.Path.GetDirectoryName(p.Dest)).Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // record every level so uninstall can remove nested folders it created
            var parts = dir!.Split(['\\', '/'], StringSplitOptions.None);
            for (var i = 1; i <= parts.Length; i++)
            {
                var rel = string.Join('\\', parts[..i]);
                if (!fs.Directory.Exists(fs.Path.Combine(gameDir, rel)) && !manifest.Directories.Contains(rel, StringComparer.OrdinalIgnoreCase))
                    manifest.Directories.Add(rel);
            }
        }

        foreach (var item in plan)
        {
            var dest = fs.Path.Combine(gameDir, item.Dest);
            tx.Copy(item.Source, dest);
            manifest.Files.Add(new ManifestFile
            {
                Path = item.Dest,
                Sha256 = Hash(dest),
                SourcePath = item.Dest == item.SourceRelative ? null : item.SourceRelative,
            });
        }

        var ini = plan.FirstOrDefault(p => p.SourceRelative.Equals(IniName, StringComparison.OrdinalIgnoreCase));
        if (ini is not null)
            tx.Copy(ini.Source, fs.Path.Combine(perlicaDir, ManifestStore.DefaultIniName));

        return plan.Count;
    }

    private int Remove(FileTransaction tx, string gameDir, InstallManifest manifest)
    {
        foreach (var file in manifest.Files)
            tx.Delete(fs.Path.Combine(gameDir, file.Path));

        foreach (var backup in manifest.Backups)
        {
            var from = fs.Path.Combine(gameDir, backup.BackupPath);
            if (fs.File.Exists(from)) tx.Move(from, fs.Path.Combine(gameDir, backup.Path));
        }

        foreach (var dir in manifest.Directories.OrderByDescending(d => d.Length))
            tx.DeleteDirectoryIfEmpty(fs.Path.Combine(gameDir, dir));
        var backupRoot = fs.Path.Combine(_store.FolderFor(gameDir), "backup");
        if (fs.Directory.Exists(backupRoot))
        {
            foreach (var dir in fs.Directory.EnumerateDirectories(backupRoot, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                tx.DeleteDirectoryIfEmpty(dir);
            tx.DeleteDirectoryIfEmpty(backupRoot);
        }
        return manifest.Files.Count;
    }

    private InstallManifest NewManifest(ReleaseInfo release, string proxyName) => new()
    {
        Tag = release.Tag,
        Channel = release.Channel,
        ProxyName = proxyName,
        InstalledAt = _time.GetUtcNow(),
    };

    private void SaveManifest(FileTransaction tx, string gameDir, InstallManifest manifest) =>
        tx.WriteAllText(_store.PathFor(gameDir), System.Text.Json.JsonSerializer.Serialize(manifest, ManifestStore.Json));

    internal string Hash(string path)
    {
        using var stream = fs.File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
