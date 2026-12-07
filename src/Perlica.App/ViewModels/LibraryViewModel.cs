using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using Perlica.Core;

namespace Perlica.App.ViewModels;

public enum LibraryFilter { All, Installed, Updates, Issues }

public sealed partial class LibraryViewModel(AppServices services) : ObservableObject
{
    private readonly List<GameViewModel> _all = [];
    private IReadOnlyList<string> _running = [];

    public ObservableCollection<GameViewModel> Games { get; } = [];
    public ObservableCollection<GameViewModel> Attention { get; } = [];

    [ObservableProperty] public partial GameViewModel? Selected { get; set; }
    [ObservableProperty] public partial LibraryFilter Filter { get; set; }
    [ObservableProperty] public partial bool IsScanning { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial string? MessageTitle { get; set; }
    [ObservableProperty] public partial InfoBarSeverity MessageSeverity { get; set; }
    [ObservableProperty] public partial string LoadingText { get; set; } = "Starting…";
    [ObservableProperty] public partial bool IsReady { get; set; }
    /// <summary>The detail panel slides in only when the user opens a game.</summary>
    [ObservableProperty] public partial bool IsDetailOpen { get; set; }

    public bool HasSelection => Selected is not null;
    public bool HasAttention => Attention.Count > 0;
    public bool IsEmpty => _all.Count == 0 && !IsScanning;
    public string CountText => Games.Count.ToString(CultureInfo.InvariantCulture);
    public string EmptyText => services.SteamPath is null
        ? "No Steam library found. Add a game by choosing its .exe, or drop the .exe here."
        : "No games found in your Steam libraries. Add a game by choosing its .exe, or drop the .exe here.";

    private bool _initialized;

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        LoadingText = "Loading your library…";
        foreach (var g in services.Library.Games) _all.Add(new GameViewModel(g, services));
        ApplyFilter();

        LoadingText = services.Library.Games.Count == 0 ? "Looking for Steam games…" : "Checking for new OptiScaler versions…";
        var scan = services.Library.Games.Count == 0 ? RescanAsync() : Task.CompletedTask;
        var releases = services.Settings.CheckOnLaunch ? LoadReleasesAsync(force: false) : LoadReleasesAsync(force: false, cacheOnly: true);
        await Task.WhenAll(scan, releases);
        LoadingText = "Checking installed files…";
        await RefreshAllAsync();
        LoadingText = "Ready";
        IsReady = true;
    }

    public async Task LoadReleasesAsync(bool force, bool cacheOnly = false)
    {
        foreach (var channel in new[] { Channel.Stable, Channel.Nightly })
        {
            try
            {
                var list = await services.Releases.GetReleasesAsync(channel, force && !cacheOnly);
                services.ReleaseLists[channel] = list;
                if (list.RateLimitedUntil is { } until)
                    Show("GitHub limit reached", $"Showing the saved list. Try again after {until.ToLocalTime():t}.", InfoBarSeverity.Warning);
            }
            catch (RateLimitException e)
            {
                Show("GitHub limit reached", e.ResetAt is { } r ? $"Try again after {r.ToLocalTime():t}." : "Try again later.", InfoBarSeverity.Warning);
            }
            catch (HttpRequestException)
            {
                Show("Can't reach GitHub", "Only versions already downloaded can be installed.", InfoBarSeverity.Warning);
            }
        }
        foreach (var g in _all) g.LoadReleases();
    }

    public async Task RescanAsync()
    {
        if (services.SteamPath is not { } steam) { OnPropertyChanged(nameof(IsEmpty)); return; }
        IsScanning = true;
        try
        {
            var found = await Task.Run(() => SteamScanner.Scan(steam).ToList());
            services.Library.MergeScan(found);
            services.Library.Save();
            foreach (var entry in services.Library.Games.Where(e => _all.All(g => g.Entry.Id != e.Id)))
                _all.Add(new GameViewModel(entry, services));
            ApplyFilter();
        }
        finally
        {
            IsScanning = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    public async Task<GameViewModel> AddExeAsync(string exePath)
    {
        var (entry, added) = services.Library.AddManual(exePath);
        services.Library.Save();
        var vm = _all.FirstOrDefault(g => g.Entry.Id == entry.Id);
        if (vm is null)
        {
            vm = new GameViewModel(entry, services);
            _all.Add(vm);
        }
        if (added) await RefreshAsync(vm);
        Filter = LibraryFilter.All;
        ApplyFilter();
        Selected = vm;
        return vm;
    }

    public void Remove(GameViewModel game)
    {
        services.Library.Remove(game.Entry.Id);
        services.Library.Save();
        _all.Remove(game);
        if (Selected == game) Selected = null;
        ApplyFilter();
    }

    public async Task RefreshAllAsync()
    {
        _running = OperatingSystem.IsWindows() ? await Task.Run(ProcessMonitor.RunningImagePaths) : [];
        var latest = Latest();
        var results = await Task.Run(() => _all.Select(g => (g, services.Inspector.Inspect(g.Entry, latest))).ToList());
        foreach (var (g, status) in results) g.Apply(status, IsRunning(g));
        ApplyFilter();
    }

    public async Task RefreshAsync(GameViewModel game)
    {
        var latest = Latest();
        var status = await Task.Run(() => services.Inspector.Inspect(game.Entry, latest));
        game.Apply(status, IsRunning(game));
        ApplyFilter();
    }

    /// <summary>Cheap check, called on a timer while the window is active.</summary>
    public async Task UpdateRunningAsync()
    {
        if (!OperatingSystem.IsWindows()) return;
        _running = await Task.Run(ProcessMonitor.RunningImagePaths);
        foreach (var g in _all) g.IsRunning = IsRunning(g);
    }

    private bool IsRunning(GameViewModel g) =>
        OperatingSystem.IsWindows() && ProcessMonitor.IsRunningFrom(
            string.IsNullOrEmpty(g.Entry.InstallRoot) ? g.Entry.ExeDirectory : g.Entry.InstallRoot, _running);

    private Dictionary<Channel, ReleaseInfo> Latest() =>
        services.ReleaseLists.Where(kv => kv.Value.Releases.Count > 0)
            .ToDictionary(kv => kv.Key, kv => kv.Value.Releases[0]);

    public IReadOnlySet<string> TagsInUse() =>
        _all.Select(g => g.Manifest?.Tag).OfType<string>().ToHashSet();

    public int UsageCount(string tag) => _all.Count(g => g.Manifest?.Tag == tag);

    private int _messageId;

    /// <summary>Shows a banner. Success banners fade away on their own after a few seconds; warnings stay until closed.</summary>
    public void Show(string title, string message, InfoBarSeverity severity)
    {
        MessageTitle = title;
        Message = message;
        MessageSeverity = severity;
        var id = ++_messageId;
        if (severity == InfoBarSeverity.Success) _ = HideLaterAsync(id);
    }

    private async Task HideLaterAsync(int id)
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        if (id == _messageId) Message = null;
    }

    partial void OnFilterChanged(LibraryFilter value) => ApplyFilter();
    partial void OnSelectedChanged(GameViewModel? oldValue, GameViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelection));
    }

    /// <summary>Brushes built in code must be rebuilt when the theme flips.</summary>
    public void RefreshBrushes()
    {
        foreach (var g in _all) g.RaiseAll();
    }

    // ---- overview counts (filter labels + empty detail panel) ---------------------------------

    public int InstalledCount => _all.Count(g => g.IsInstalled);
    public int UpdatesCount => _all.Count(g => g.State == GameState.UpdateAvailable);
    public int IssuesCount => _all.Count(g => g.State is GameState.Broken or GameState.Modified || g.ShowExeWarning);
    public int NotInstalledCount => _all.Count(g => g.State == GameState.NotInstalled);
    public int ManualCount => _all.Count(g => g.State == GameState.Unmanaged);

    public int AllCount => _all.Count;

    /// <summary>A filter is on and nothing is in it.</summary>
    public bool NoMatches => _all.Count > 0 && Games.Count == 0;
    public string NoMatchesText => Filter switch
    {
        LibraryFilter.Installed => "OptiScaler isn't installed in any game yet.",
        LibraryFilter.Updates => "Everything is up to date.",
        LibraryFilter.Issues => "No games need attention.",
        _ => "No games.",
    };
    public string AllLabel => $"All  {_all.Count}";
    public string InstalledLabel => $"Installed  {InstalledCount}";
    public string UpdatesLabel => $"Updates  {UpdatesCount}";
    public string IssuesLabel => $"Issues  {IssuesCount}";

    public void ApplyFilter()
    {
        var list = _all
            .Where(g => Filter switch
            {
                LibraryFilter.Installed => g.IsInstalled,
                LibraryFilter.Updates => g.State == GameState.UpdateAvailable,
                LibraryFilter.Issues => g.State is GameState.Broken or GameState.Modified || g.ShowExeWarning,
                _ => true,
            })
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        Sync(Games, list);
        Sync(Attention, _all.Where(g => g.NeedsAttention).OrderBy(g => g.Name).ToList());
        foreach (var name in new[]
                 {
                     nameof(CountText), nameof(AllCount), nameof(NoMatches), nameof(NoMatchesText), nameof(HasAttention), nameof(IsEmpty), nameof(InstalledCount), nameof(UpdatesCount),
                     nameof(IssuesCount), nameof(NotInstalledCount), nameof(ManualCount), nameof(AllLabel),
                     nameof(InstalledLabel), nameof(UpdatesLabel), nameof(IssuesLabel),
                 })
            OnPropertyChanged(name);
    }

    /// <summary>Updates a collection in place so the selection and scroll position survive.</summary>
    private static void Sync(ObservableCollection<GameViewModel> target, IReadOnlyList<GameViewModel> source)
    {
        for (var i = target.Count - 1; i >= 0; i--)
            if (!source.Contains(target[i])) target.RemoveAt(i);
        for (var i = 0; i < source.Count; i++)
        {
            var index = target.IndexOf(source[i]);
            if (index == i) continue;
            if (index >= 0) target.Move(index, i);
            else target.Insert(i, source[i]);
        }
    }
}
