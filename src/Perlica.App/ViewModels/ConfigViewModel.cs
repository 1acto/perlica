using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Perlica.Core;

namespace Perlica.App.ViewModels;

public sealed record ChoiceItem(string Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One editable key. "auto" is always offered first, labelled with what auto means.</summary>
public sealed partial class SettingViewModel : ObservableObject
{
    private string _saved;

    public SettingViewModel(ConfigSetting setting)
    {
        Setting = setting;
        _saved = Normalize(setting.Value);
        Value = _saved;

        Basic = ConfigCatalog.Find(setting.Section, setting.Key);
        var auto = new ChoiceItem(OptiConfig.Auto, string.IsNullOrEmpty(setting.DefaultText) ? "Auto" : $"Auto ({Basic?.OptionLabels?.GetValueOrDefault(setting.DefaultText) ?? Short(setting.DefaultText)})");
        Choices = setting.Kind switch
        {
            SettingKind.Bool => [auto, new("true", "On"), new("false", "Off")],
            SettingKind.Choice => [auto, .. setting.Options.Select(o => new ChoiceItem(o.Value, Friendly(o)))],
            _ => [],
        };
        // keep a value the list doesn't know about instead of silently dropping it
        if (Choices.Count > 0 && !Choices.Any(c => c.Value.Equals(Value, StringComparison.OrdinalIgnoreCase)))
            Choices.Add(new ChoiceItem(Value, $"{Value} (current)"));
    }

    public ConfigSetting Setting { get; }
    /// <summary>Plain name and help when this key is in the Basic list.</summary>
    public BasicSetting? Basic { get; }
    public bool IsBasic => Basic is not null;
    /// <summary>The plain name in Basic view, OptiScaler's key name in Advanced.</summary>
    [ObservableProperty] public partial bool UseFriendly { get; set; }
    public string Label => UseFriendly && Basic is { } b ? b.Label : Key;
    public string Help => UseFriendly && Basic is { } b ? b.Help : Description;
    public bool HasHelp => Help.Length > 0;
    /// <summary>In Basic view the real key is shown small, so guides that name it can still be followed.</summary>
    public string KeyNote => UseFriendly && Basic is not null ? $"{Section} → {Key}" : "";
    partial void OnUseFriendlyChanged(bool value)
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Help));
        OnPropertyChanged(nameof(HasHelp));
        OnPropertyChanged(nameof(KeyNote));
    }

    private string Friendly(ConfigOption o) =>
        Basic?.OptionLabels?.GetValueOrDefault(o.Value) is { } nice ? $"{nice} ({o.Value})" : o.Label;

    public string Key => Setting.Key;
    public string Section => Setting.Section;
    public string Description => Setting.Description;
    public bool HasDescription => Setting.Description.Length > 0;
    public List<ChoiceItem> Choices { get; }
    public bool IsChoice => Choices.Count > 0;
    public bool IsTyped => !IsChoice;

    public string Placeholder => string.IsNullOrEmpty(Setting.DefaultText) ? "auto" : $"auto · {Short(Setting.DefaultText)}";

    public string Hint => Setting.Kind switch
    {
        SettingKind.Number when Setting.Min is { } min && Setting.Max is { } max => $"{(Setting.IsInteger ? "Whole number" : "Number")} from {min} to {max}",
        SettingKind.Number when Setting.Min is { } min => $"{(Setting.IsInteger ? "Whole number" : "Number")}, {min} or more",
        SettingKind.Number => Setting.IsInteger ? "Whole number" : "Number",
        _ => "",
    };

    [ObservableProperty] public partial string Value { get; set; }
    /// <summary>The section tag only helps when results come from several sections (a search).</summary>
    [ObservableProperty] public partial bool ShowSection { get; set; }

    public ChoiceItem? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => c.Value.Equals(Value, StringComparison.OrdinalIgnoreCase));
        set { if (value is not null) Value = value.Value; }
    }

    /// <summary>Text box binding: empty means auto.</summary>
    public string Text
    {
        get => Value.Equals(OptiConfig.Auto, StringComparison.OrdinalIgnoreCase) ? "" : Value;
        set => Value = Normalize(value);
    }

    public bool IsValid => OptiConfig.IsValid(Setting, Value);
    /// <summary>The hint and the error say the same thing; show one at a time.</summary>
    public Visibility ShowHint => Hint.Length > 0 && IsValid ? Visibility.Visible : Visibility.Collapsed;
    public string Error => IsValid ? "" : Hint.Length > 0 ? $"Expected: {Hint.ToLowerInvariant()}" : "Not an accepted value";
    public bool IsChanged => !Value.Equals(_saved, StringComparison.Ordinal);
    public bool IsCustom => !Value.Equals(OptiConfig.Auto, StringComparison.OrdinalIgnoreCase);

    partial void OnValueChanged(string value)
    {
        OnPropertyChanged(nameof(SelectedChoice));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(ShowHint));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(IsCustom));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    /// <summary>Screen readers get the section too: many keys share names like "Enabled".</summary>
    public string AccessibleName => UseFriendly && Basic is { } b ? b.Label : $"{Section}: {Key}";
    public override string ToString() => $"{AccessibleName}, {(SelectedChoice?.Label ?? (IsCustom ? Value : "auto"))}";

    public void ResetToAuto() => Value = OptiConfig.Auto;
    public void Revert() => Value = _saved;
    public void MarkSaved() { _saved = Value; OnPropertyChanged(nameof(IsChanged)); }

    /// <summary>Every word of the query must appear somewhere, in any order: "menu key" finds "Key that opens the in-game menu".</summary>
    public bool Matches(string query)
    {
        if (query.Length == 0) return true;
        var text = $"{Key} {Section} {Description} {Basic?.Label} {Basic?.Help}";
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string? v) => string.IsNullOrWhiteSpace(v) ? OptiConfig.Auto : v.Trim();
    private static string Short(string s) => s.Length <= 40 ? s : s[..40].TrimEnd() + "…";
}

public sealed partial class SectionViewModel(string name, IReadOnlyList<SettingViewModel> settings) : ObservableObject
{
    public string Name { get; } = name;
    public IReadOnlyList<SettingViewModel> Settings { get; } = settings;
    public int CustomCount => Settings.Count(s => s.IsCustom);
    public string CountText => CustomCount > 0 ? $"{CustomCount} set" : "";
    public void Refresh() { OnPropertyChanged(nameof(CustomCount)); OnPropertyChanged(nameof(CountText)); }
    public override string ToString() => CustomCount > 0 ? $"{Name}, {CustomCount} set by hand" : Name;
}

/// <summary>Editor for one game's OptiScaler.ini.</summary>
public sealed partial class ConfigViewModel : ObservableObject
{
    private string _text = "";
    private List<SettingViewModel> _all = [];

    public ConfigViewModel(GameViewModel game)
    {
        Game = game;
        IniPath = Path.Combine(game.Path, Installer.IniName);
    }

    public GameViewModel Game { get; }
    public string IniPath { get; }

    public ObservableCollection<SectionViewModel> Sections { get; } = [];
    public ObservableCollection<SettingViewModel> Visible { get; } = [];

    [ObservableProperty] public partial SectionViewModel? SelectedSection { get; set; }
    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial bool OnlyCustom { get; set; }
    /// <summary>Basic: the short list with plain names. Advanced: every section with OptiScaler's key names.</summary>
    [ObservableProperty] public partial bool IsAdvanced { get; set; }
    public bool IsBasicView => !IsAdvanced;
    public string ModeText => IsAdvanced
        ? "Every setting, grouped the way OptiScaler.ini is."
        : "The settings people change most. Switch to Advanced for everything else.";
    [ObservableProperty] public partial string? LoadError { get; set; }

    public int ChangedCount => _all.Count(s => s.IsChanged);
    public bool HasChanges => ChangedCount > 0;
    public bool CanSave => HasChanges && _all.All(s => s.IsValid);
    public int InvalidCount => _all.Count(s => !s.IsValid);

    /// <summary>Also says why Save is off, when a value needs fixing.</summary>
    public string ChangesText => InvalidCount > 0
        ? $"{InvalidCount} value{(InvalidCount == 1 ? " needs" : "s need")} fixing before you can save"
        : ChangedCount switch
        {
            0 => "No unsaved changes",
            1 => "1 unsaved change",
            var n => $"{n} unsaved changes",
        };
    public string SummaryText => $"{_all.Count(s => s.IsCustom)} of {_all.Count} settings are set by hand; the rest use auto.";
    public bool IsEmpty => Visible.Count == 0;

    public void Load()
    {
        try
        {
            _text = File.ReadAllText(IniPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LoadError = e.Message;
            return;
        }

        _all = [];
        Sections.Clear();
        foreach (var section in OptiConfig.Parse(_text))
        {
            var items = section.Settings.Select(s => new SettingViewModel(s) { UseFriendly = !IsAdvanced }).ToList();
            foreach (var i in items) i.Changed += OnSettingChanged;
            _all.AddRange(items);
            Sections.Add(new SectionViewModel(section.Name, items));
        }
        Filter();
        RaiseCounts();
    }

    private void OnSettingChanged(object? sender, EventArgs e)
    {
        if (sender is SettingViewModel s) Sections.FirstOrDefault(x => x.Name == s.Section)?.Refresh();
        RaiseCounts();
    }

    private void RaiseCounts()
    {
        OnPropertyChanged(nameof(ChangedCount));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(InvalidCount));
        OnPropertyChanged(nameof(ChangesText));
        OnPropertyChanged(nameof(SummaryText));
    }

    partial void OnQueryChanged(string value) => Filter();
    partial void OnOnlyCustomChanged(bool value) => Filter();
    partial void OnIsAdvancedChanged(bool value)
    {
        foreach (var s in _all) s.UseFriendly = !value;
        OnPropertyChanged(nameof(IsBasicView));
        OnPropertyChanged(nameof(ModeText));
        Filter();
    }
    partial void OnSelectedSectionChanged(SectionViewModel? value) => Filter();

    public void Filter()
    {
        var q = Query.Trim();
        // a search or "only mine" looks through every section; otherwise show the chosen one
        var everywhere = q.Length > 0 || OnlyCustom;
        IEnumerable<SettingViewModel> source = everywhere ? _all
            : !IsAdvanced ? _all.Where(s => s.IsBasic).OrderBy(s => ConfigCatalog.Order(s.Section, s.Key))
            : SelectedSection?.Settings ?? _all;
        Visible.Clear();
        foreach (var s in source.Where(s => s.Matches(q) && (!OnlyCustom || s.IsCustom || s.IsChanged)))
        {
            // a plain name needs no section tag; a raw key found by search does
            s.ShowSection = everywhere && !(s.UseFriendly && s.IsBasic);
            Visible.Add(s);
        }
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void DiscardChanges()
    {
        foreach (var s in _all.Where(s => s.IsChanged)) s.Revert();
    }

    /// <summary>Writes only edited values; every comment and line in the file stays where it was.</summary>
    public void Save()
    {
        var changes = _all.Where(s => s.IsChanged).Select(s => (s.Section, s.Key, s.Value)).ToList();
        if (changes.Count == 0) return;
        var text = OptiConfig.Apply(_text, changes);
        var tmp = IniPath + ".perlica-tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, IniPath, overwrite: true);
        _text = text;
        foreach (var s in _all.Where(s => s.IsChanged)) s.MarkSaved();
        RaiseCounts();
    }
}
