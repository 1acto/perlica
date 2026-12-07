using System.Diagnostics;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Perlica.App.ViewModels;
using Perlica.App.Views;

namespace Perlica.App;

public sealed partial class MainWindow : Window
{
    private readonly DispatcherTimer _runningTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _active = true;

    public LibraryViewModel Library { get; } = new(App.Services);

    public MainWindow()
    {
        InitializeComponent();
        VersionBadge.Text = "v" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "Perlica.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = 960;
            p.PreferredMinimumHeight = 600;
        }
        ApplyBackdrop(App.Services.Settings.Backdrop);
        ApplyTheme(App.Services.Settings.Theme);

        Activated += (_, e) => _active = e.WindowActivationState != WindowActivationState.Deactivated;
        _runningTimer.Tick += async (_, _) => { if (_active) await Library.UpdateRunningAsync(); };
        RootGrid.Loaded += OnLoaded;
        RootGrid.ActualThemeChanged += OnActualThemeChanged;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) SplashPulse.Begin();
        var minimum = Task.Delay(1200);
        Nav.SelectedItem = Nav.Items[0];
        await Library.InitializeAsync();
        await minimum;
        _runningTimer.Start();
        SplashOut.Begin();

        if (!App.Services.Settings.AcceptedDisclaimer)
        {
            var tour = await Onboarding.ShowAsync(RootGrid.XamlRoot);
            App.Services.Settings.AcceptedDisclaimer = true;
            App.Services.SaveSettings();
            if (tour) StartTour();
        }
    }

    private void OnSplashOutCompleted(object? sender, object e)
    {
        SplashPulse.Stop();
        Splash.Visibility = Visibility.Collapsed;
    }

    /// <summary>Opens the Library and walks through its main parts.</summary>
    public void StartTour()
    {
        Nav.SelectedItem = LibraryNavItem;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ContentFrame.Content is LibraryPage page) _ = page.StartTourAsync(VersionsNavItem);
        });
    }

    public void GoTo(string tag) =>
        Nav.SelectedItem = Nav.Items.FirstOrDefault(i => i.Tag as string == tag) ?? Nav.Items[0];

    public void ApplyBackdrop(string kind)
    {
        if (kind == "Mica")
        {
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
            return;
        }
        var acrylic = new ClearAcrylicBackdrop(App.Services.Settings.Transparency / 100.0);
        acrylic.SetDark(RootGrid.ActualTheme != ElementTheme.Light);
        SystemBackdrop = acrylic;
    }

    /// <summary>Live update from the Settings slider.</summary>
    public void SetTransparency(int percent)
    {
        if (SystemBackdrop is ClearAcrylicBackdrop acrylic) acrylic.Transparency = percent / 100.0;
    }

    public void ApplyTheme(string theme)
    {
        RootGrid.RequestedTheme = theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        SyncTitleBar();
    }

    /// <summary>Caption buttons and code-made brushes don't follow RequestedTheme by themselves.</summary>
    private void SyncTitleBar() =>
        AppWindow.TitleBar.PreferredTheme = RootGrid.ActualTheme == ElementTheme.Light ? TitleBarTheme.Light : TitleBarTheme.Dark;

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        SyncTitleBar();
        (SystemBackdrop as ClearAcrylicBackdrop)?.SetDark(RootGrid.ActualTheme != ElementTheme.Light);
        Library.RefreshBrushes();
    }

    public void ShowError(string title, string message) =>
        _ = Dialogs.MessageAsync(RootGrid.XamlRoot, title, message);

    /// <summary>Opens the OptiScaler.ini editor for one game. Back returns to the Library as it was.</summary>
    public void OpenConfig(GameViewModel game) =>
        ContentFrame.Navigate(typeof(ConfigPage), game, new SlideNavigationTransitionInfo { Effect = SlideNavigationTransitionEffect.FromRight });

    private SelectorBarItem? _lastNav;
    private bool _revertingNav;

    private async void OnNavSelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_revertingNav) return;
        // don't lose unsaved config edits by clicking the menu
        if (ContentFrame.Content is ConfigPage config && !await config.ConfirmLeaveAsync())
        {
            _revertingNav = true;
            sender.SelectedItem = _lastNav;
            _revertingNav = false;
            return;
        }
        _lastNav = sender.SelectedItem;
        if (ContentFrame.Content is ConfigPage && sender.SelectedItem?.Tag as string == "library" && ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
            return;
        }
        var page = (sender.SelectedItem?.Tag as string) switch
        {
            "settings" => typeof(SettingsPage),
            "versions" => typeof(VersionsPage),
            "library" => typeof(LibraryPage),
            _ => typeof(HomePage),
        };
        if (ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page, null, new EntranceNavigationTransitionInfo());
    }
}
