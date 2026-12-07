using CommunityToolkit.Mvvm.ComponentModel;
using Perlica.Core;

namespace Perlica.App.ViewModels;

/// <summary>One optional component in the panel: on means its files are installed.</summary>
public sealed partial class ExtraChoice : ObservableObject
{
    private readonly Action _changed;

    public ExtraChoice(OptionalComponent component, Action changed)
    {
        Component = component;
        _changed = changed;
    }

    public OptionalComponent Component { get; }
    public string Name => Component.Name;
    public string Help => Component.Help;

    [ObservableProperty] public partial bool IsOn { get; set; } = true;
    /// <summary>False when the chosen version doesn't ship this component (known once it's downloaded).</summary>
    [ObservableProperty] public partial bool InRelease { get; set; } = true;

    public string Note => InRelease ? Help : "Not part of the chosen version, so there's nothing to install.";

    partial void OnIsOnChanged(bool value) => _changed();
    partial void OnInReleaseChanged(bool value) => OnPropertyChanged(nameof(Note));

    public override string ToString() => $"{Name}, {(IsOn ? "installed" : "left out")}";
}
