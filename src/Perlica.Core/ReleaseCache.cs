using System.Security.Cryptography;
using SharpCompress.Archives;

namespace Perlica.Core;

public sealed record DownloadProgress(string Stage, long Done, long Total);

public sealed class ChecksumMismatchException(string expected, string actual)
    : Exception("The download didn't match GitHub's checksum and was deleted.")
{
    public string Expected { get; } = expected;
    public string Actual { get; } = actual;
}

public sealed record CachedVersion(string Tag, string Directory, long SizeBytes, DateTime LastUsed);

/// <summary>
/// Downloaded and extracted releases under %LOCALAPPDATA%\Perlica\versions\&lt;tag&gt;\.
/// </summary>
public sealed class ReleaseCache(HttpClient http, string root)
{
    private const string CompleteMarker = ".complete";
    public const int KeepUnused = 5;

    public string Root => root;

    /// <summary>True when the release can be installed offline.</summary>
    public bool IsCached(string tag) => File.Exists(Path.Combine(DirFor(tag), CompleteMarker));

    public string ExtractedPath(string tag) => Path.Combine(DirFor(tag), "files");

    /// <summary>Downloads, verifies and extracts a release if needed. Returns the extracted folder.</summary>
    /// <returns>Whether the checksum was verified (false when GitHub gave none).</returns>
    public async Task<(string Path, bool Verified)> EnsureAsync(ReleaseInfo release, IProgress<DownloadProgress>? progress = null, CancellationToken ct = default)
    {
        var dir = DirFor(release.Tag);
        var files = ExtractedPath(release.Tag);
        if (IsCached(release.Tag))
        {
            Touch(dir);
            return (files, true);
        }

        Directory.CreateDirectory(dir);
        var archive = Path.Combine(dir, SafeName(release.AssetName));
        var part = archive + ".part";

        string actual;
        using (var response = await http.GetAsync(release.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? release.AssetSize;
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var target = File.Create(part);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                sha.AppendData(buffer, 0, read);
                done += read;
                progress?.Report(new DownloadProgress("Downloading", done, total));
            }
            actual = Convert.ToHexStringLower(sha.GetHashAndReset());
        }

        progress?.Report(new DownloadProgress("Verifying", 0, 0));
        if (release.Sha256 is { } expected && !expected.Equals(actual, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(part);
            throw new ChecksumMismatchException(expected, actual);
        }
        File.Move(part, archive, overwrite: true);

        progress?.Report(new DownloadProgress("Extracting", 0, 0));
        if (Directory.Exists(files)) Directory.Delete(files, recursive: true);
        Extract(archive, files);
        // the archive was verified already; keeping it would double the disk use
        File.Delete(archive);
        await File.WriteAllTextAsync(Path.Combine(dir, CompleteMarker), actual, ct);
        return (files, release.Sha256 is not null);
    }

    internal static void Extract(string archivePath, string destination)
    {
        var destRoot = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var archive = ArchiveFactory.OpenArchive(archivePath, new SharpCompress.Readers.ReaderOptions());
        foreach (var entry in archive.Entries)
        {
            if (entry.IsDirectory || string.IsNullOrEmpty(entry.Key)) continue;
            var target = Path.GetFullPath(Path.Combine(destination, entry.Key));
            if (!target.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Archive entry escapes the target folder: {entry.Key}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input = entry.OpenEntryStream();
            using var output = File.Create(target);
            input.CopyTo(output);
        }
    }

    public IReadOnlyList<CachedVersion> List()
    {
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateDirectories(root)
            .Where(d => File.Exists(Path.Combine(d, CompleteMarker)))
            .Select(d => new CachedVersion(
                Path.GetFileName(d), d,
                new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length),
                Directory.GetLastWriteTimeUtc(d)))
            .ToList();
    }

    public void Delete(string tag)
    {
        var dir = DirFor(tag);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    /// <summary>Keeps every version in use plus the <see cref="KeepUnused"/> most recently used others.</summary>
    public int Prune(IReadOnlySet<string> inUse)
    {
        var unused = List().Where(v => !inUse.Contains(v.Tag)).OrderByDescending(v => v.LastUsed).Skip(KeepUnused).ToList();
        foreach (var v in unused) Delete(v.Tag);
        return unused.Count;
    }

    private string DirFor(string tag) => Path.Combine(root, SafeName(tag));

    private static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return cleaned is "." or ".." ? "_" : cleaned;
    }

    private static void Touch(string dir)
    {
        try { Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow); } catch (IOException) { /* only affects cache cleanup order */ }
    }
}
