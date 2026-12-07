using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Perlica.Core;

/// <summary>
/// Source of truth for what Perlica put into a game folder.
/// Lives at &lt;game&gt;\.perlica\manifest.json.
/// </summary>
public sealed class InstallManifest
{
    public int SchemaVersion { get; set; } = 1;
    public required string Tag { get; set; }
    public required Channel Channel { get; set; }
    public bool Pinned { get; set; }
    public required string ProxyName { get; set; }
    public DateTimeOffset InstalledAt { get; set; }
    public List<ManifestFile> Files { get; set; } = [];
    public List<BackupEntry> Backups { get; set; } = [];
    /// <summary>Folders Perlica created (relative), removed on uninstall when empty.</summary>
    public List<string> Directories { get; set; } = [];
    public List<HistoryEntry> History { get; set; } = [];
    /// <summary>
    /// The user's ini edits that the installed version doesn't have. Kept so that switching back
    /// (e.g. a rollback) puts them back instead of losing them.
    /// </summary>
    public List<SetAsideSetting> SetAside { get; set; } = [];
    /// <summary>Optional components (see <see cref="Components"/>) the user chose not to install. Kept across switches.</summary>
    public List<string> Skipped { get; set; } = [];
}

public sealed class SetAsideSetting
{
    public required string Section { get; init; }
    public required string Key { get; init; }
    public required string Value { get; init; }
}

public sealed class ManifestFile
{
    /// <summary>Path relative to the game exe folder.</summary>
    public required string Path { get; init; }
    public required string Sha256 { get; init; }
    /// <summary>Path inside the release archive (differs from Path for the renamed proxy dll).</summary>
    public string? SourcePath { get; init; }
}

public sealed class BackupEntry
{
    /// <summary>Original file location, relative to the game exe folder.</summary>
    public required string Path { get; init; }
    /// <summary>Where the original was moved, relative to the game exe folder.</summary>
    public required string BackupPath { get; init; }
}

public sealed class HistoryEntry
{
    public required DateTimeOffset At { get; init; }
    public required string Action { get; init; }
    public string? FromTag { get; init; }
    public Channel? FromChannel { get; init; }
    public string? ToTag { get; init; }
    public Channel? ToChannel { get; init; }
}

public sealed class ManifestStore(IFileSystem fs)
{
    public const string FolderName = ".perlica";
    public const string FileName = "manifest.json";
    /// <summary>Pristine copy of the ini that shipped with the installed version; used for merges.</summary>
    public const string DefaultIniName = "OptiScaler.default.ini";

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string FolderFor(string gameDir) => fs.Path.Combine(gameDir, FolderName);
    public string PathFor(string gameDir) => fs.Path.Combine(gameDir, FolderName, FileName);

    public InstallManifest? Load(string gameDir)
    {
        var path = PathFor(gameDir);
        if (!fs.File.Exists(path)) return null;
        return JsonSerializer.Deserialize<InstallManifest>(fs.File.ReadAllText(path), Json);
    }

    public void Save(string gameDir, InstallManifest manifest)
    {
        fs.Directory.CreateDirectory(FolderFor(gameDir));
        var path = PathFor(gameDir);
        var tmp = path + ".tmp";
        fs.File.WriteAllText(tmp, JsonSerializer.Serialize(manifest, Json));
        fs.File.Move(tmp, path, overwrite: true);
    }
}
