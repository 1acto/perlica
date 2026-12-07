namespace Perlica.Core;

public sealed record IniKey(string Section, string Key)
{
    public override string ToString() => string.IsNullOrEmpty(Section) ? Key : $"[{Section}] {Key}";
}

public sealed record DroppedSetting(IniKey Key, string Value);

public sealed record IniMergeReport(IReadOnlyList<IniKey> Kept, IReadOnlyList<DroppedSetting> Dropped)
{
    /// <summary>Edits that an earlier switch had to drop and that this version supports again.</summary>
    public IReadOnlyList<IniKey> Restored { get; init; } = [];
}

/// <summary>
/// Carries the user's edits from one OptiScaler.ini to the ini of another version.
/// A user edit is any key whose value differs from the ini that shipped with the old version.
/// </summary>
public static class IniMerger
{
    private static readonly IEqualityComparer<IniKey> KeyComparer = new IniKeyComparer();

    public static (string Text, IniMergeReport Report) Merge(string? oldDefault, string oldCurrent, string newDefault)
    {
        if (oldDefault is null)
            return (newDefault, new IniMergeReport([], []));

        var defaults = Parse(oldDefault);
        var edits = Parse(oldCurrent)
            .Where(kv => !defaults.TryGetValue(kv.Key, out var d) || d != kv.Value)
            .ToDictionary(kv => kv.Key, kv => kv.Value, KeyComparer);

        var kept = new List<IniKey>();
        var lines = SplitLines(newDefault);
        var section = "";
        for (var i = 0; i < lines.Count; i++)
        {
            if (TryParseSection(lines[i], out var s)) { section = s; continue; }
            if (!TryParseKeyValue(lines[i], out var key, out _)) continue;
            var id = new IniKey(section, key);
            if (edits.Remove(id, out var value))
            {
                lines[i] = $"{key}={value}";
                kept.Add(id);
            }
        }

        var dropped = edits.Select(kv => new DroppedSetting(kv.Key, kv.Value)).ToList();
        var newline = newDefault.Contains("\r\n") ? "\r\n" : "\n";
        return (string.Join(newline, lines), new IniMergeReport(kept, dropped));
    }

    public static Dictionary<IniKey, string> Parse(string text)
    {
        var result = new Dictionary<IniKey, string>(KeyComparer);
        var section = "";
        foreach (var line in SplitLines(text))
        {
            if (TryParseSection(line, out var s)) { section = s; continue; }
            if (TryParseKeyValue(line, out var key, out var value))
                result[new IniKey(section, key)] = value;
        }
        return result;
    }

    /// <summary>Sets one value in ini text, keeping everything else as is. Adds the key if missing.</summary>
    public static string SetValue(string text, string section, string key, string value)
    {
        var lines = SplitLines(text);
        var current = "";
        var sectionEnd = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (TryParseSection(lines[i], out var s))
            {
                if (current.Equals(section, StringComparison.OrdinalIgnoreCase)) break;
                current = s;
                if (current.Equals(section, StringComparison.OrdinalIgnoreCase)) sectionEnd = i + 1;
                continue;
            }
            if (!current.Equals(section, StringComparison.OrdinalIgnoreCase)) continue;
            sectionEnd = i + 1;
            if (TryParseKeyValue(lines[i], out var k, out _) && k.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"{k}={value}";
                return Join(text, lines);
            }
        }
        if (sectionEnd < 0)
        {
            lines.Add($"[{section}]");
            lines.Add($"{key}={value}");
        }
        else lines.Insert(sectionEnd, $"{key}={value}");
        return Join(text, lines);
    }

    private static string Join(string original, List<string> lines) =>
        string.Join(original.Contains("\r\n") ? "\r\n" : "\n", lines);

    private static List<string> SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n').ToList();

    private static bool TryParseSection(string line, out string section)
    {
        var t = line.Trim();
        if (t.Length > 1 && t[0] == '[' && t[^1] == ']') { section = t[1..^1].Trim(); return true; }
        section = "";
        return false;
    }

    private static bool TryParseKeyValue(string line, out string key, out string value)
    {
        key = value = "";
        var t = line.Trim();
        if (t.Length == 0 || t[0] is ';' or '#') return false;
        var eq = t.IndexOf('=');
        if (eq <= 0) return false;
        key = t[..eq].Trim();
        value = t[(eq + 1)..].Trim();
        return true;
    }

    private sealed class IniKeyComparer : IEqualityComparer<IniKey>
    {
        public bool Equals(IniKey? x, IniKey? y) =>
            x is not null && y is not null &&
            string.Equals(x.Section, y.Section, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(IniKey k) => HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(k.Section),
            StringComparer.OrdinalIgnoreCase.GetHashCode(k.Key));
    }
}
