using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Perlica.Core;

namespace Perlica.App.Views;

public sealed partial class SettingsPage : Page
{
    private readonly AppServices _services = App.Services;
    private bool _loading = true;

    public SettingsPage()
    {
        InitializeComponent();
        var s = _services.Settings;
        ThemeBox.SelectedItem = s.Theme;
        ChannelBox.SelectedItem = s.DefaultChannel.ToString();
        ProxyBox.ItemsSource = ProxyNames.All;
        ProxyBox.SelectedItem = s.DefaultProxy;
        CheckOptiSwitch.IsOn = s.CheckOnLaunch;
        CheckAppSwitch.IsOn = s.CheckPerlicaUpdates;
        CoversSwitch.IsOn = s.FindCoversOnline;
        BackdropBox.SelectedIndex = s.Backdrop == "Mica" ? 1 : 0;
        TransparencySlider.Value = s.Transparency;
        TransparencyValue.Text = $"{s.Transparency}%";
        TransparencyRow.Visibility = Ui.Visible(s.Backdrop != "Mica");

        SteamText.Text = _services.SteamPath is { } steam
            ? string.Join(Environment.NewLine, SteamScanner.LibraryFolders(steam))
            : "Steam wasn't found on this PC.";
        RenderCache();
        VersionText.Text = $"Perlica {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";
        _loading = false;
    }

    private void RenderCache()
    {
        var size = _services.Cache.List().Sum(v => v.SizeBytes);
        CacheText.Text = $"{_services.Cache.Root} · {Ui.Size(size)}";
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedItem is not string theme) return;
        _services.Settings.Theme = theme;
        _services.SaveSettings();
        App.Window.ApplyTheme(theme);
    }

    private void OnDefaultsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _services.Settings;
        if (ChannelBox.SelectedItem is string ch) s.DefaultChannel = Enum.Parse<Channel>(ch);
        if (ProxyBox.SelectedItem is string proxy) s.DefaultProxy = proxy;
        s.CheckOnLaunch = CheckOptiSwitch.IsOn;
        s.CheckPerlicaUpdates = CheckAppSwitch.IsOn;
        s.FindCoversOnline = CoversSwitch.IsOn;
        _services.SaveSettings();
    }

    private void OnBackdropChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || (BackdropBox.SelectedItem as ComboBoxItem)?.Tag is not string kind) return;
        _services.Settings.Backdrop = kind;
        _services.SaveSettings();
        App.Window.ApplyBackdrop(kind);
        TransparencyRow.Visibility = Ui.Visible(kind != "Mica");
    }

    private void OnTransparencyChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (TransparencyValue is not null) TransparencyValue.Text = $"{(int)e.NewValue}%";
        if (_loading) return;
        _services.Settings.Transparency = (int)e.NewValue;
        _services.SaveSettings();
        App.Window.SetTransparency((int)e.NewValue);
    }

    private void OnTour(object sender, RoutedEventArgs e) => App.Window.StartTour();

    private void OnClearCache(object sender, RoutedEventArgs e)
    {
        var inUse = App.Window.Library.TagsInUse();
        foreach (var v in _services.Cache.List().Where(v => !inUse.Contains(v.Tag)))
            _services.Cache.Delete(v.Tag);
        RenderCache();
    }
}
