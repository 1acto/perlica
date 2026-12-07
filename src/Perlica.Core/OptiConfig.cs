using System.Globalization;
using System.Text.RegularExpressions;

namespace Perlica.Core;

public enum SettingKind { Bool, Choice, Number, Text }

public sealed record ConfigOption(string Value, string Label);

/// <summary>One key in OptiScaler.ini, with what its comments say about it.</summary>
public sealed class ConfigSetting
{
    public required string Section { get; init; }
    public required string Key { get; init; }
    /// <summary>Value in the file. "auto" means OptiScaler decides.</summary>
    public required string Value { get; init; }
    public string Description { get; init; } = "";
    public SettingKind Kind { get; init; } = SettingKind.Text;
    public IReadOnlyList<ConfigOption> Options { get; init; } = [];
    public double? Min { get; init; }
    public double? Max { get; init; }
    public bool IsInteger { get; init; }
    /// <summary>What "auto" means, from "Default (auto) is …".</summary>
    public string DefaultText { get; init; } = "";
}

public sealed record ConfigSection(string Name, IReadOnlyList<ConfigSetting> Settings);

/// <summary>
/// Reads OptiScaler.ini into editable settings. Each key's comment block describes it; the line holding
/// "Default (auto) is …" tells the type: "true or false", a comma list of choices, a number range, or free text.
/// Saving changes only the value of each edited key, so every comment in the file stays.
/// </summary>
public static partial class OptiConfig
{
    public const string Auto = "auto";

    public static IReadOnlyList<ConfigSection> Parse(string text)
    {
        var sections = new List<ConfigSection>();
        List<ConfigSetting>? current = null;
        var section = "";
        var comments = new List<string>();
        List<string> lastComments = [];

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { comments.Clear(); continue; }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                current = [];
                sections.Add(new ConfigSection(section, current));
                comments.Clear();
                lastComments = [];
                continue;
            }

            if (line[0] is ';' or '#')
            {
                var c = line.TrimStart(';', '#').Trim();
                if (c.Length > 0 && !Banner().IsMatch(c)) comments.Add(c);
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq <= 0 || current is null) continue;

            // keys right below another key share its comment block (e.g. RectLeft/RectTop/…)
            var block = comments.Count > 0 ? [.. comments] : lastComments;
            lastComments = block;
            comments.Clear();
            current.Add(Describe(section, line[..eq].Trim(), line[(eq + 1)..].Trim(), block));
        }
        return sections.Where(s => s.Settings.Count > 0).ToList();
    }

    private static ConfigSetting Describe(string section, string key, string value, List<string> comments)
    {
        var typeIndex = comments.FindLastIndex(c => c.Contains("Default (auto) is", StringComparison.OrdinalIgnoreCase));
        var description = string.Join("\n", comments.Where((_, i) => i != typeIndex));
        if (typeIndex < 0)
            return new ConfigSetting { Section = section, Key = key, Value = value, Description = description };

        var typeLine = comments[typeIndex];
        var at = typeLine.IndexOf("Default (auto) is", StringComparison.OrdinalIgnoreCase);
        var spec = typeLine[..at].Trim().TrimEnd('-').Trim();
        var defaultText = typeLine[(at + "Default (auto) is".Length)..].Trim();

        var setting = new ConfigSetting { Section = section, Key = key, Value = value, Description = description, DefaultText = defaultText };

        if (spec.Equals("true or false", StringComparison.OrdinalIgnoreCase) ||
            (spec.Length == 0 && defaultText is "true" or "false"))
            return Copy(setting, SettingKind.Bool);

        if (Range().Match(spec) is { Success: true } range)
        {
            var min = Number(range.Groups["min"].Value);
            var max = Number(range.Groups["max"].Value);
            var integer = !spec.Contains('.') && !spec.Contains("float", StringComparison.OrdinalIgnoreCase);
            return Copy(setting, SettingKind.Number, min: min, max: max, integer: integer);
        }

        if (NumberWords().IsMatch(spec))
            return Copy(setting, SettingKind.Number, integer: !spec.Contains("float", StringComparison.OrdinalIgnoreCase),
                min: spec.Contains("uint", StringComparison.OrdinalIgnoreCase) || spec.Contains("> 0") ? 0 : null);

        var options = SplitOptions(spec);
        if (options.Count >= 2)
            return Copy(setting, SettingKind.Choice, options: options);

        // choices written on their own line above the "Default" line ("xess, fsr21, fsr22, dlss")
        foreach (var c in comments.Where((_, i) => i != typeIndex))
        {
            var listed = SplitOptions(c);
            if (listed.Count >= 2) return Copy(setting, SettingKind.Choice, options: listed);
        }

        // numbered choices: "0 = FSR 4.0.2", "1 = 2X" or "0: Input | 1: Time between Present calls"
        var numbered = comments.Where((_, i) => i != typeIndex)
            .SelectMany(c => c.Split('|'))
            .Select(p => NumberedOption().Match(p.Trim()))
            .Where(m => m.Success)
            .Select(m => new ConfigOption(m.Groups[1].Value, $"{m.Groups[1].Value} · {m.Groups[2].Value.Trim()}"))
            .DistinctBy(o => o.Value)
            .ToList();
        if (numbered.Count >= 2)
            return Copy(setting, SettingKind.Choice, options: numbered);

        // the default is a number: treat it as a number field
        if (Number(DefaultNumber().Match(defaultText).Value) is not null && DefaultNumber().IsMatch(defaultText))
            return Copy(setting, SettingKind.Number, integer: !defaultText.Split(' ')[0].Contains('.'));

        return setting;
    }

    private static ConfigSetting Copy(ConfigSetting s, SettingKind kind, IReadOnlyList<ConfigOption>? options = null,
        double? min = null, double? max = null, bool integer = false) => new()
        {
            Section = s.Section,
            Key = s.Key,
            Value = s.Value,
            Description = s.Description,
            DefaultText = s.DefaultText,
            Kind = kind,
            Options = options ?? [],
            Min = min,
            Max = max,
            IsInteger = integer,
        };

    /// <summary>"fsr22 (native DX11), xess (native DX11, Arc only), dlss" → fsr22, xess, dlss with their notes.</summary>
    internal static List<ConfigOption> SplitOptions(string spec)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < spec.Length; i++)
        {
            if (spec[i] == '(') depth++;
            else if (spec[i] == ')') depth = Math.Max(0, depth - 1);
            else if (spec[i] == ',' && depth == 0) { parts.Add(spec[start..i]); start = i + 1; }
        }
        parts.Add(spec[start..]);

        var options = new List<ConfigOption>();
        foreach (var p in parts.Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            var m = Token().Match(p);
            if (!m.Success) return [];          // not a list of values, just prose with commas
            var note = p[m.Length..].Trim();
            if (note.Length > 0 && !note.StartsWith('(')) return [];
            options.Add(new ConfigOption(m.Value, note.Length > 0 ? $"{m.Value} {note}" : m.Value));
        }
        return options;
    }

    private static double? Number(string s)
    {
        if (s.Contains("inf", StringComparison.OrdinalIgnoreCase) || s.Contains("max", StringComparison.OrdinalIgnoreCase)) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>Is this a value the setting accepts? "auto" and empty always are.</summary>
    public static bool IsValid(ConfigSetting s, string value)
    {
        if (value.Length == 0 || value.Equals(Auto, StringComparison.OrdinalIgnoreCase)) return true;
        switch (s.Kind)
        {
            case SettingKind.Bool:
                return value is "true" or "false";
            case SettingKind.Choice:
                return s.Options.Any(o => o.Value.Equals(value, StringComparison.OrdinalIgnoreCase));
            case SettingKind.Number:
                // key codes and flags are written in hex in OptiScaler's own docs ("ShortcutKey=0x2D")
                if (s.IsInteger && value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    return long.TryParse(value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return false;
                if (s.IsInteger && !double.IsInteger(n)) return false;
                return (s.Min is not { } min || n >= min) && (s.Max is not { } max || n <= max);
            default:
                return true;
        }
    }

    /// <summary>Writes changed values into the ini text, leaving comments and layout alone.</summary>
    public static string Apply(string text, IEnumerable<(string Section, string Key, string Value)> changes)
    {
        foreach (var (section, key, value) in changes)
            text = IniMerger.SetValue(text, section, key, value.Length == 0 ? Auto : value);
        return text;
    }

    [GeneratedRegex(@"^[-=_*]{3,}$")] private static partial Regex Banner();
    [GeneratedRegex(@"^(?:from\s+)?(?<min>-?\d+(?:\.\d+)?)\s*(?:to|-)\s*(?<max>-?\d+(?:\.\d+)?|infinite|max\b.*)", RegexOptions.IgnoreCase)]
    private static partial Regex Range();
    [GeneratedRegex(@"^(integer|int|uint|float|number)\b", RegexOptions.IgnoreCase)] private static partial Regex NumberWords();
    [GeneratedRegex(@"^[A-Za-z0-9_.\-]+")] private static partial Regex Token();
    [GeneratedRegex(@"^(-?\d+)\s*[=:]\s*(.+)$")] private static partial Regex NumberedOption();
    [GeneratedRegex(@"^-?\d+(\.\d+)?(?=\s|$)")] private static partial Regex DefaultNumber();
}
