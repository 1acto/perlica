using System.IO.Abstractions;

namespace Perlica.Core;

/// <summary>
/// Records every file change so a failed operation can put the game folder back exactly as it was.
/// Deletes are moves into a staging folder until <see cref="Commit"/>.
/// </summary>
internal sealed class FileTransaction : IDisposable
{
    private readonly IFileSystem _fs;
    private readonly string _staging;
    private readonly Stack<Action> _undo = new();
    private bool _done;

    public FileTransaction(IFileSystem fs, string gameDir)
    {
        _fs = fs;
        _staging = fs.Path.Combine(gameDir, ".perlica-tx-" + Guid.NewGuid().ToString("N")[..8]);
    }

    public void CreateDirectory(string path)
    {
        if (_fs.Directory.Exists(path)) return;
        var parent = _fs.Path.GetDirectoryName(path);
        if (parent is not null) CreateDirectory(parent);
        _fs.Directory.CreateDirectory(path);
        _undo.Push(() => { if (_fs.Directory.Exists(path) && !_fs.Directory.EnumerateFileSystemEntries(path).Any()) _fs.Directory.Delete(path); });
    }

    public void Copy(string source, string dest)
    {
        if (_fs.File.Exists(dest)) Delete(dest);
        CreateDirectory(_fs.Path.GetDirectoryName(dest)!);
        _fs.File.Copy(source, dest);
        _undo.Push(() => { if (_fs.File.Exists(dest)) _fs.File.Delete(dest); });
    }

    public void WriteAllText(string path, string text)
    {
        if (_fs.File.Exists(path)) Delete(path);
        CreateDirectory(_fs.Path.GetDirectoryName(path)!);
        _fs.File.WriteAllText(path, text);
        _undo.Push(() => { if (_fs.File.Exists(path)) _fs.File.Delete(path); });
    }

    public void Move(string source, string dest)
    {
        if (_fs.File.Exists(dest)) Delete(dest);
        CreateDirectory(_fs.Path.GetDirectoryName(dest)!);
        _fs.File.Move(source, dest);
        _undo.Push(() => _fs.File.Move(dest, source));
    }

    public void Delete(string path)
    {
        if (!_fs.File.Exists(path)) return;
        _fs.Directory.CreateDirectory(_staging);
        var staged = _fs.Path.Combine(_staging, Guid.NewGuid().ToString("N"));
        _fs.File.Move(path, staged);
        _undo.Push(() => _fs.File.Move(staged, path));
    }

    public void DeleteDirectoryIfEmpty(string path)
    {
        if (!_fs.Directory.Exists(path) || _fs.Directory.EnumerateFileSystemEntries(path).Any()) return;
        _fs.Directory.Delete(path);
        _undo.Push(() => _fs.Directory.CreateDirectory(path));
    }

    public void Commit()
    {
        _done = true;
        _undo.Clear();
        if (_fs.Directory.Exists(_staging)) _fs.Directory.Delete(_staging, recursive: true);
    }

    public void Rollback()
    {
        if (_done) return;
        _done = true;
        List<Exception> errors = [];
        while (_undo.TryPop(out var undo))
        {
            try { undo(); } catch (Exception e) { errors.Add(e); }
        }
        if (_fs.Directory.Exists(_staging) && !_fs.Directory.EnumerateFileSystemEntries(_staging).Any())
            _fs.Directory.Delete(_staging);
        if (errors.Count > 0) throw new AggregateException("Rollback was incomplete.", errors);
    }

    public void Dispose() => Rollback();
}
