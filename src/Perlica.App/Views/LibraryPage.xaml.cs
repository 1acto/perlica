using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Perlica.App.ViewModels;
using Perlica.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.UI;

namespace Perlica.App.Views;

public sealed partial class LibraryPage : Page
{
    private readonly AppServices _services = App.Services;

    public LibraryViewModel ViewModel => App.Window.Library;
    public IReadOnlyList<ProxyOption> ProxyOptions => Core.ProxyNames.Options;

    public LibraryPage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelChanged;
        Loaded += (_, _) =>
        {
            if (new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) AuraLoop.Begin();
            TintAura(ViewModel.Selected, animate: false);
        };
        Unloaded += (_, _) => AuraLoop.Stop();
        ActualThemeChanged += (_, _) => TintAura(ViewModel.Selected, animate: false);
    }

    // ---- aura -----------------------------------------------------------------------------

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.Selected)) TintAura(ViewModel.Selected, animate: true);
    }

    /// <summary>Fades the aura to the selected game's colour (accent colour when nothing is selected).</summary>
    private void TintAura(GameViewModel? game, bool animate)
    {
        var accent = (Color)Application.Current.Resources["SystemAccentColorLight2"];
        var main = game?.AuraColor ?? accent;
        var dark = ActualTheme == ElementTheme.Dark;
        var targets = new (GradientStop Stop, Color Color)[]
        {
            (AuraAInner, Ui.WithAlpha(main, (byte)(dark ? 0x66 : 0x55))),
            (AuraAMid, Ui.WithAlpha(main, (byte)(dark ? 0x26 : 0x20))),
            (AuraAOuter, Ui.WithAlpha(main, 0)),
            (AuraBInner, Ui.WithAlpha(accent, (byte)(dark ? 0x33 : 0x28))),
            (AuraBOuter, Ui.WithAlpha(accent, 0)),
        };

        if (!animate || !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
        {
            foreach (var (stop, color) in targets) stop.Color = color;
            return;
        }

        var board = new Storyboard();
        foreach (var (stop, color) in targets)
        {
            var anim = new ColorAnimation
            {
                To = color,
                Duration = TimeSpan.FromMilliseconds(700),
                EnableDependentAnimation = true,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            Storyboard.SetTarget(anim, stop);
            Storyboard.SetTargetProperty(anim, "Color");
            board.Children.Add(anim);
        }
        board.Begin();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        // the Home tiles can pre-set a filter
        var item = FilterBar.Items.FirstOrDefault(i => i.Tag as string == ViewModel.Filter.ToString());
        if (item is not null) FilterBar.SelectedItem = item;
    }

    // ---- game panel (slide-in over a blurred library) ---------------------------------------

    private void OnGameClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not GameViewModel g) return;
        ViewModel.Selected = g;
        // each game starts at the top: its state and main action, not the last game's scroll position
        DetailScroll.ChangeView(null, 0, null, disableAnimation: true);
        OpenDetail();
    }

    private void OnShowAll(object sender, RoutedEventArgs e) => FilterBar.SelectedItem = FilterBar.Items[0];

    private void OpenDetail()
    {
        if (DetailHost.Visibility == Visibility.Visible) return;
        DetailHost.Visibility = Visibility.Visible;
        Animate(open: true);
    }

    public void CloseDetail()
    {
        if (DetailHost.Visibility != Visibility.Visible) return;
        Animate(open: false);
    }

    /// <summary>Slide + fade in from the right; the grid reflows once when the column opens or closes.</summary>
    private void Animate(bool open)
    {
        var fast = !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        var duration = TimeSpan.FromMilliseconds(fast ? 1 : open ? 220 : 140);
        var board = new Storyboard();
        var slide = new DoubleAnimation
        {
            From = open ? 40 : 0,
            To = open ? 0 : 40,
            Duration = duration,
            EasingFunction = new CubicEase { EasingMode = open ? EasingMode.EaseOut : EasingMode.EaseIn },
        };
        Storyboard.SetTarget(slide, DetailSlide);
        Storyboard.SetTargetProperty(slide, "X");
        var fade = new DoubleAnimation { From = open ? 0 : 1, To = open ? 1 : 0, Duration = duration };
        Storyboard.SetTarget(fade, DetailPanel);
        Storyboard.SetTargetProperty(fade, "Opacity");
        board.Children.Add(slide);
        board.Children.Add(fade);
        if (!open) board.Completed += (_, _) =>
        {
            DetailHost.Visibility = Visibility.Collapsed;
            ViewModel.Selected = null;
        };
        board.Begin();
    }

    /// <summary>Lets the user point Perlica at the real game exe (e.g. when a launcher installed the game elsewhere).</summary>
    private async void OnChooseExe(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { CanChangeExe: true } g) return;
        var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.Window.AppWindow.Id);
        picker.FileTypeFilter.Add(".exe");
        var result = await picker.PickSingleFileAsync();
        if (result?.Path is not { } path) return;
        if (!ExeLocator.LooksLikeGame(path) &&
            !await Dialogs.ConfirmAsync(XamlRoot, "Use this file?",
                Dialogs.Text($"{Path.GetFileName(path)} looks like a launcher or helper, not the game. OptiScaler only works next to the game's own .exe."),
                "Use it anyway", primaryIsDefault: false))
            return;
        try
        {
            _services.Library.SetExe(g.Entry.Id, path);
            _services.Library.Save();
        }
        catch (InvalidOperationException ex)
        {
            App.Window.ShowError("Can't change the .exe", ex.Message);
            return;
        }
        await ViewModel.RefreshAsync(g);
    }

    private async void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { CanChangeExe: true } g) return;
        var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(App.Window.AppWindow.Id);
        var result = await picker.PickSingleFolderAsync();
        if (result?.Path is not { } folder) return;

        if (ExeLocator.FindMainExe(folder) is null &&
            !await Dialogs.ConfirmAsync(XamlRoot, "No game .exe in this folder",
                Dialogs.Text("Perlica couldn't find the game's .exe in this folder or below it. If the game is still downloading, finish installing it first. Use this folder anyway?"),
                "Use this folder", primaryIsDefault: false))
            return;
        try
        {
            _services.Library.SetFolder(g.Entry.Id, folder);
            _services.Library.Save();
        }
        catch (InvalidOperationException ex)
        {
            App.Window.ShowError("Can't change the folder", ex.Message);
            return;
        }
        await ViewModel.RefreshAsync(g);
    }

    private void OnEditConfig(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is { } g) App.Window.OpenConfig(g);
    }

    private void OnCloseDetail(object sender, RoutedEventArgs e) => CloseDetail();
    private void OnEscape(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
    {
        if (DetailHost.Visibility != Visibility.Visible) return;
        e.Handled = true;
        CloseDetail();
    }

    private void OnChannelChecked(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is { } g && (sender as FrameworkElement)?.Tag is string tag)
            g.SelectedChannel = Enum.Parse<Channel>(tag);
    }

    // ---- tour ------------------------------------------------------------------------------

    /// <summary>Four short tips pointing at the parts of the Library people need first.</summary>
    public async Task StartTourAsync(FrameworkElement versionsNavItem)
    {
        await Task.Delay(400);
        var firstCard = GamesGrid.ContainerFromIndex(0) as FrameworkElement;
        var steps = new (FrameworkElement? Target, string Title, string Text)[]
        {
            (firstCard ?? GamesGrid, "Your games", "Steam games appear here by themselves. Once OptiScaler is in a game, a badge in the corner shows its state. Click a game to install, switch or remove OptiScaler."),
            (FilterBar, "Filter by state", "The numbers tell you how many games are in each group. Issues lists games that need setting up or have missing files."),
            (AddGameButton, "Add any game", "Not on Steam? Pick the game's .exe here, or drop it onto the window."),
            (versionsNavItem, "Every OptiScaler build", "See Stable and Nightly releases with their notes, and what's already downloaded."),
        };

        for (var i = 0; i < steps.Length; i++)
        {
            var (target, title, text) = steps[i];
            var tip = new TeachingTip
            {
                Title = $"{title}  ·  {i + 1} of {steps.Length}",
                Subtitle = text,
                Target = target,
                // beside the cards, not on top of the ones it talks about
                PreferredPlacement = i == 0 ? TeachingTipPlacementMode.Right : TeachingTipPlacementMode.Auto,
                ActionButtonContent = i == steps.Length - 1 ? "Done" : "Next",
                CloseButtonContent = i == steps.Length - 1 ? "Close" : "Skip tour",
                IsLightDismissEnabled = false,
            };
            var next = new TaskCompletionSource<bool>();
            tip.ActionButtonClick += (_, _) => { next.TrySetResult(true); tip.IsOpen = false; };
            tip.CloseButtonClick += (_, _) => next.TrySetResult(false);
            tip.Closed += (_, _) => next.TrySetResult(false);
            TourHost.Children.Add(tip);
            tip.IsOpen = true;
            var go = await next.Task;
            TourHost.Children.Remove(tip);
            if (!go) break;
        }
        _services.Settings.TourDone = true;
        _services.SaveSettings();
    }

    // ---- library --------------------------------------------------------------------------

    private async void OnRescan(object sender, RoutedEventArgs e)
    {
        await ViewModel.RescanAsync();
        await ViewModel.LoadReleasesAsync(force: true);
        await ViewModel.RefreshAllAsync();
    }

    private void OnRescanAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; OnRescan(s, new RoutedEventArgs()); }
    private void OnAddAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e) { e.Handled = true; OnAddGame(s, new RoutedEventArgs()); }

    private async void OnAddGame(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.Window.AppWindow.Id);
        picker.FileTypeFilter.Add(".exe");
        var result = await picker.PickSingleFileAsync();
        if (result?.Path is { } path) await AddAndShow(path);
    }

    private async Task AddAndShow(string exePath)
    {
        var game = await ViewModel.AddExeAsync(exePath);
        FilterBar.SelectedItem = FilterBar.Items[0];
        GamesGrid.ScrollIntoView(game);
    }

    private void OnFilterChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem?.Tag is string tag && Enum.TryParse<LibraryFilter>(tag, out var filter))
            ViewModel.Filter = filter;
    }

    private void OnMessageClosed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.Message = null;

    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GameViewModel g) g.IsHovered = true;
    }

    private void OnCardPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GameViewModel g) g.IsHovered = false;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add game";
        DropOverlay.Visibility = Visibility.Visible;
    }

    protected override void OnDragLeave(DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        var exe = items.OfType<StorageFile>().FirstOrDefault(f => f.FileType.Equals(".exe", StringComparison.OrdinalIgnoreCase));
        if (exe is null)
        {
            ViewModel.Show("Can't add that", "Only .exe files can be added.", InfoBarSeverity.Warning);
            return;
        }
        await AddAndShow(exe.Path);
    }

    private static GameViewModel? FromTag(object sender) => (sender as FrameworkElement)?.Tag as GameViewModel;

    private void OnOpenFolder(object sender, RoutedEventArgs e) { if (FromTag(sender) is { } g) OpenFolder(g.Path); }
    private void OnOpenSelectedFolder(object sender, RoutedEventArgs e) { if (ViewModel.Selected is { } g) OpenFolder(g.Path); }

    private static void OpenFolder(string path) => Ui.OpenInExplorer(path);

    private void OnCopyPath(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender) is not { } g) return;
        var data = new DataPackage();
        data.SetText(g.Path);
        Clipboard.SetContent(data);
    }

    private void OnRemoveFromLibrary(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender) is { } g) ViewModel.Remove(g);
    }

    private async void OnChangelog(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected?.SelectedRelease is { HtmlUrl.Length: > 0 } r)
            await Windows.System.Launcher.LaunchUriAsync(new Uri(r.HtmlUrl));
    }

    private async void OnVerify(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is { } g) await ViewModel.RefreshAsync(g);
    }

    // ---- actions --------------------------------------------------------------------------

    private async void OnQuickAction(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender) is not { } g) return;
        ViewModel.Selected = g;
        switch (g.QuickAction)
        {
            case PrimaryKind.Install:
                var release = _services.ReleasesFor(_services.Settings.DefaultChannel).FirstOrDefault()
                              ?? _services.ReleasesFor(Other(_services.Settings.DefaultChannel)).FirstOrDefault();
                await InstallFlow(g, release, g.SelectedProxy, askChoices: true);
                break;
            case PrimaryKind.Update:
                await SwitchFlow(g, g.LatestInChannel, g.Manifest!.ProxyName, "Updated");
                break;
            case PrimaryKind.Switch:
                await SwitchFlow(g, _services.ReleasesFor(Other(g.Manifest!.Channel)).FirstOrDefault(), g.Manifest.ProxyName, "Switched");
                break;
            case PrimaryKind.Repair:
                await RepairFlow(g);
                break;
        }
    }

    private async void OnDetailAction(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } g) return;
        switch (g.DetailAction)
        {
            case PrimaryKind.Install: await InstallFlow(g, g.SelectedRelease, g.SelectedProxy, askChoices: false); break;
            case PrimaryKind.Update: await SwitchFlow(g, g.SelectedRelease, g.SelectedProxy, "Updated"); break;
            case PrimaryKind.Switch: await SwitchFlow(g, g.SelectedRelease, g.SelectedProxy, "Switched"); break;
            case PrimaryKind.Repair: await RepairFlow(g); break;
        }
    }

    private async void OnRollback(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { RollbackTarget: { } target } g) return;
        var release = Resolve(target.Tag, target.Channel);
        if (release is null)
        {
            App.Window.ShowError("Version not available", $"{Ui.Name(target.Tag, target.Channel)} is no longer listed on GitHub and isn't downloaded.");
            return;
        }
        await SwitchFlow(g, release, g.Manifest!.ProxyName, "Rolled back");
    }

    private void OnUninstallFromMenu(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender) is not { } g) return;
        ViewModel.Selected = g;
        OnUninstall(sender, e);
    }

    private async void OnUninstall(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { Manifest: { } m, CanAct: true } g) return;
        var keep = new CheckBox { Content = "Keep a copy of my OptiScaler.ini" };
        var body = new StackPanel { Spacing = 8, MaxWidth = 440 };
        body.Children.Add(Dialogs.Text($"{m.Files.Count} files will be removed."));
        if (m.Backups.Count > 0) body.Children.Add(Dialogs.Text($"{m.Backups.Count} original file{(m.Backups.Count == 1 ? "" : "s")} will be restored ({string.Join(", ", m.Backups.Select(b => b.Path))})."));
        // only warn about losing edits when there are some
        if (g.Files.Any(f => f.Check == FileCheck.Edited))
        {
            body.Children.Add(Dialogs.Text("Your OptiScaler.ini edits will be removed with it.", secondary: true));
            keep.Content = "Keep a copy of my OptiScaler.ini (saved in the game folder under .perlica)";
            body.Children.Add(keep);
        }

        if (!await Dialogs.ConfirmAsync(XamlRoot, $"Uninstall OptiScaler from {g.Name}?", body, "Uninstall", primaryIsDefault: false)) return;

        // read UI state here: the work runs on a background thread, which must not touch XAML objects
        var keepCopy = keep.IsChecked == true;
        var path = g.Path;
        var result = await Run(g, () => _services.Installer.Uninstall(path, keepCopy));
        if (result is null) return;
        await ViewModel.RefreshAsync(g);
        var lines = new List<string> { $"{result.FilesRemoved} files removed", $"{result.FilesRestored} original files restored" };
        if (result.KeptIniCopy is { } copy) lines.Add($"Your ini was kept at {copy}");
        // a banner, not another dialog: the outcome is simple and nothing needs deciding
        ViewModel.Show($"OptiScaler removed from {g.Name}",
            (result.KeptIniCopy is null ? "The game folder is back to how it was. " : $"A copy of your OptiScaler.ini is at {result.KeptIniCopy}. ")
            + string.Join(" · ", lines), InfoBarSeverity.Success);
    }

    /// <param name="askChoices">
    /// From a card (nothing chosen yet) the dialog offers channel and DLL. From the panel the user already chose them,
    /// so the install starts right away; only anti-cheat or a file conflict still stops to ask.
    /// </param>
    private async Task InstallFlow(GameViewModel g, ReleaseInfo? release, string proxy, bool askChoices)
    {
        if (release is null) { NoVersions(); return; }
        if (g.Status?.AntiCheat.Count > 0 && !await Dialogs.AntiCheatAsync(XamlRoot, g.Name, g.Status.AntiCheat)) return;

        if (askChoices)
        {
            // Channel and DLL can be chosen right here, so a quick install never sends people elsewhere.
            var chosen = release;
            var stable = _services.ReleasesFor(Channel.Stable).FirstOrDefault();
            var nightly = _services.ReleasesFor(Channel.Nightly).FirstOrDefault();
            var channelPick = new RadioButtons { MaxColumns = 2, Header = "Channel" };
            channelPick.Items.Add(new RadioButton { Content = $"Stable  ·  {stable?.Tag ?? "unavailable"}", IsEnabled = stable is not null, Tag = stable });
            channelPick.Items.Add(new RadioButton { Content = $"Nightly  ·  {nightly?.Tag.Replace("nightly-", "") ?? "unavailable"}", IsEnabled = nightly is not null, Tag = nightly });
            channelPick.SelectedIndex = release.Channel == Channel.Nightly ? 1 : 0;
            if (release.Tag != (release.Channel == Channel.Nightly ? nightly : stable)?.Tag)
                channelPick.Header = $"Channel (you picked {release.DisplayName})";

            var hint = Dialogs.Text(Core.ProxyNames.Describe(proxy).When, secondary: true);
            var proxyPick = new ComboBox { Header = "Load OptiScaler as", HorizontalAlignment = HorizontalAlignment.Stretch, DisplayMemberPath = "Name" };
            foreach (var o in Core.ProxyNames.Options) proxyPick.Items.Add(o);
            proxyPick.SelectedItem = Core.ProxyNames.Options.FirstOrDefault(o => o.Name == proxy) ?? Core.ProxyNames.Options[0];
            proxyPick.SelectionChanged += (_, _) => { if (proxyPick.SelectedItem is ProxyOption o) hint.Text = $"{o.Label}. {o.When}"; };
            hint.Text = $"{Core.ProxyNames.Describe(proxy).Label}. {Core.ProxyNames.Describe(proxy).When}";

            var body = new StackPanel { Spacing = 14, Width = 420 };
            body.Children.Add(Dialogs.Text(g.Name));
            body.Children.Add(channelPick);
            body.Children.Add(Dialogs.Text("Stable is tested. Nightly has the newest fixes and may break.", secondary: true));
            body.Children.Add(proxyPick);
            body.Children.Add(hint);
            if (!await Dialogs.ConfirmAsync(XamlRoot, "Install OptiScaler", body, "Install")) return;

            if ((channelPick.SelectedItem as RadioButton)?.Tag is ReleaseInfo picked && picked.Channel != release.Channel) chosen = picked;
            release = chosen;
            if (proxyPick.SelectedItem is ProxyOption po) proxy = po.Name;
        }

        var files = await Download(release);
        if (files is null) return;

        var onConflict = ConflictResolution.Fail;
        var skip = g.SkippedComponents();
        var conflicts = _services.Installer.FindConflicts(g.Path, files, proxy, skip);
        if (conflicts.Count > 0)
        {
            var free = Core.ProxyNames.All.FirstOrDefault(p => !File.Exists(Path.Combine(g.Path, p)));
            var choice = await Dialogs.ConflictAsync(XamlRoot, conflicts, proxy, free);
            if (choice is null) return;
            if (choice == "replace") onConflict = ConflictResolution.BackupAndReplace;
            else proxy = choice;
        }

        var p = proxy;
        var movedFrom = g.ProxyMovedFrom; // read before the refresh below resets it
        var result = await Run(g, () => _services.Installer.Install(g.Path, release, files, p, onConflict, skip));
        if (result is null) return;
        await ViewModel.RefreshAsync(g);
        var keptOther = movedFrom is { } taken && result.ProxyName != taken
            ? $"Your other mod's {taken} was left untouched. "
            : conflicts.Count > 0 && onConflict == ConflictResolution.Fail ? $"The existing {conflicts[0]} was left untouched. " : "";
        await ShowResult($"OptiScaler {release.DisplayName} is ready in {g.Name}", result,
            tip: $"{keptOther}Start the game and press Insert to open the OptiScaler menu.");
    }

    private async Task SwitchFlow(GameViewModel g, ReleaseInfo? release, string proxy, string action)
    {
        if (release is null) { NoVersions(); return; }
        var m = g.Manifest!;
        // same version and DLL: only the extra files change
        var filesOnly = release.Tag == m.Tag && proxy == m.ProxyName;
        if (filesOnly) action = "Changed extra files";
        var verb = filesOnly ? "Apply" : action switch { "Updated" => "Update", "Rolled back" => "Roll back", _ => "Switch" };
        var body = new StackPanel { Spacing = 6, MaxWidth = 440 };
        body.Children.Add(Dialogs.Text(g.Name));
        if (!filesOnly) body.Children.Add(Dialogs.Text($"{Ui.Name(m.Tag, m.Channel)} → {release.DisplayName}{(proxy != m.ProxyName ? $" · as {proxy}" : "")}", secondary: true));
        var skip = g.SkippedComponents();
        var adds = m.Skipped.Except(skip, StringComparer.OrdinalIgnoreCase).ToList();
        var drops = skip.Except(m.Skipped, StringComparer.OrdinalIgnoreCase).ToList();
        if (adds.Count > 0) body.Children.Add(Dialogs.Text($"Adds: {ExtraNames(adds)}", secondary: true));
        if (drops.Count > 0) body.Children.Add(Dialogs.Text($"Removes: {ExtraNames(drops)}", secondary: true));
        body.Children.Add(Dialogs.Text("Your OptiScaler.ini settings are kept.", secondary: true));
        if (release.Channel == Channel.Nightly)
            body.Children.Add(Dialogs.Text("Nightly is a test build: newest fixes, but it may break. You can roll back any time.", secondary: true));
        if (!await Dialogs.ConfirmAsync(XamlRoot, filesOnly ? "Change extra files" : $"{verb} OptiScaler", body, verb)) return;

        var files = await Download(release);
        if (files is null) return;

        var result = await Run(g, () => _services.Installer.Switch(g.Path, release, files, proxy, action, skip));
        if (result is null) return;
        await ViewModel.RefreshAsync(g);
        await ShowResult(filesOnly ? $"Extra files updated in {g.Name}" : $"{(action == "Rolled back" ? "Rolled back" : action)}: {Ui.Name(m.Tag, m.Channel)} → {release.DisplayName}", result,
            tip: "Changes apply the next time the game starts.");
    }

    private static string ExtraNames(IEnumerable<string> ids) =>
        string.Join(", ", ids.Select(id => Components.All.FirstOrDefault(c => c.Id == id)?.Name ?? id));

    private async Task RepairFlow(GameViewModel g)
    {
        var m = g.Manifest!;
        var release = Resolve(m.Tag, m.Channel);
        if (release is null)
        {
            App.Window.ShowError("Can't repair", $"{Ui.Name(m.Tag, m.Channel)} isn't downloaded and isn't listed on GitHub any more. Switch to another version instead.");
            return;
        }
        var broken = g.Files.Where(f => !f.IsBackup && f.Check is FileCheck.Missing or FileCheck.Modified).Select(f => f.Path).ToList();
        var body = new StackPanel { Spacing = 6, MaxWidth = 440 };
        body.Children.Add(Dialogs.Text($"These files will be put back: {string.Join(", ", broken)}"));
        body.Children.Add(Dialogs.Text("OptiScaler.ini won't be touched.", secondary: true));
        if (!await Dialogs.ConfirmAsync(XamlRoot, $"Repair {g.Name}", body, "Repair")) return;

        var files = await Download(release);
        if (files is null) return;
        var count = await Run(g, () => (int?)_services.Installer.Repair(g.Path, files));
        if (count is null) return;
        await ViewModel.RefreshAsync(g);
        ViewModel.Show($"{g.Name} repaired", $"{count} file{(count == 1 ? "" : "s")} put back. OptiScaler.ini wasn't touched.", InfoBarSeverity.Success);
    }

    /// <summary>
    /// Success shows as a banner. A dialog only when there's something to read carefully:
    /// ini settings the new version dropped.
    /// </summary>
    private Task ShowResult(string headline, InstallResult result, string? tip = null)
    {
        if (result.IniReport is not { Dropped.Count: > 0 })
        {
            var restored = result.IniReport is { Restored.Count: > 0 } r ? $" Brought back {r.Restored.Count} setting(s) from before." : "";
            ViewModel.Show(headline, $"{tip}{restored} {result.FilesAdded} files added · {result.FilesBackedUp} backed up.".Trim(), InfoBarSeverity.Success);
            return Task.CompletedTask;
        }
        return Dialogs.ShowAsync(new ContentDialog
        {
            Title = "Done",
            Content = Dialogs.ResultBody(headline,
                new[] { $"{result.FilesAdded} files added · {result.FilesBackedUp} files backed up" },
                result.IniReport, tip),
            CloseButtonText = "Done",
        }, XamlRoot);
    }

    /// <summary>Downloads (with a progress dialog) unless the release is already cached.</summary>
    private async Task<string?> Download(ReleaseInfo release)
    {
        if (_services.Cache.IsCached(release.Tag)) return _services.Cache.ExtractedPath(release.Tag);

        var dialog = Dialogs.Progress($"Getting {release.DisplayName}", out var status, out var bar);
        var shown = Dialogs.ShowAsync(dialog, XamlRoot);
        var progress = new Progress<DownloadProgress>(p =>
        {
            bar.IsIndeterminate = p.Total <= 0;
            if (p.Total > 0) bar.Value = 100.0 * p.Done / p.Total;
            status.Text = p.Total > 0 ? $"{p.Stage} {Ui.Size(p.Done)} / {Ui.Size(p.Total)}" : p.Stage + "…";
        });
        try
        {
            var (path, verified) = await _services.Cache.EnsureAsync(release, progress);
            if (!verified) ViewModel.Show("No checksum", "GitHub didn't provide a checksum for this file, so it couldn't be verified.", InfoBarSeverity.Warning);
            _services.Cache.Prune(ViewModel.TagsInUse());
            return path;
        }
        catch (ChecksumMismatchException)
        {
            Dialogs.CloseProgress(dialog); await shown;
            App.Window.ShowError("Download verification failed", "The file didn't match GitHub's checksum and was deleted. Try again.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
        {
            Dialogs.CloseProgress(dialog); await shown;
            App.Window.ShowError("Download failed", ex.Message);
        }
        finally
        {
            Dialogs.CloseProgress(dialog);
            await shown;
        }
        return null;
    }

    /// <summary>Runs a file operation off the UI thread and explains any failure.</summary>
    private async Task<T?> Run<T>(GameViewModel g, Func<T> work) where T : class?
    {
        g.IsBusy = true;
        try
        {
            return await Task.Run(work);
        }
        catch (UnauthorizedAccessException)
        {
            App.Window.ShowError("Administrator permission needed",
                $"{g.Path} is protected. Perlica 0.1 can't ask for permission yet: close Perlica and run it as administrator to change this game. No files were changed.");
        }
        catch (ConflictException ex)
        {
            App.Window.ShowError("Files already exist", $"{ex.Message}\n\nNo files were changed.");
        }
        catch (UnmanagedInstallException ex)
        {
            App.Window.ShowError("OptiScaler was installed manually", ex.Message);
        }
        catch (Exception ex)
        {
            App.Window.ShowError("Something went wrong", $"No changes were kept: your game folder was rolled back.\n\n{ex.Message}");
        }
        finally
        {
            g.IsBusy = false;
        }
        await ViewModel.RefreshAsync(g);
        return null;
    }

    private async Task<int?> Run(GameViewModel g, Func<int?> work) => (await Run<object>(g, () => work()!)) as int?;

    private ReleaseInfo? Resolve(string tag, Channel channel) =>
        _services.Find(tag, channel) ??
        (_services.Cache.IsCached(tag) ? new ReleaseInfo(tag, channel, DateTimeOffset.MinValue, "", "", 0, null, "", "") : null);

    private void NoVersions() =>
        ViewModel.Show("No versions loaded", "Perlica couldn't get the list of OptiScaler versions from GitHub. Check your connection and press Rescan.", InfoBarSeverity.Warning);

    private static Channel Other(Channel c) => c == Channel.Stable ? Channel.Nightly : Channel.Stable;
}
