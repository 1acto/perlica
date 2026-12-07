using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Perlica.Core;
using Windows.UI;

namespace Perlica.App.ViewModels;

public enum PrimaryKind { None, Install, Switch, Update, Repair }

public sealed record HistoryItem(string Text, string Date);

public sealed partial class GameViewModel : ObservableObject
{
    private readonly AppServices _services;
    private bool _loading;

    public GameViewModel(GameEntry entry, AppServices services)
    {
        Entry = entry;
        _services = services;
        Extras = Components.All.Select(c => new ExtraChoice(c, OnExtrasChanged)).ToList();
        Initial = string.IsNullOrEmpty(entry.Name) ? "?" : entry.Name[..1].ToUpperInvariant();
        CoverColor = Ui.ColorFor(entry.Name, 0.32, 0.30);
        AuraColor = Ui.ColorFor(entry.Name, 0.75, 0.58);
        CoverBrush = new SolidColorBrush(CoverColor);
        StartCover();
        _loading = true;
        SelectedChannel = services.Settings.DefaultChannel;
        SelectedProxy = services.Settings.DefaultProxy;
        _loading = false;
    }

    // ---- optional components (fakenvapi, Nukem's FG) ----

    public IReadOnlyList<ExtraChoice> Extras { get; }
    public IReadOnlyList<string> SkippedComponents() => Extras.Where(e => !e.IsOn).Select(e => e.Component.Id).ToList();
    private bool ExtrasDiffer => Manifest is { } m && !SkippedComponents().ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(m.Skipped);

    /// <summary>Says what the extras choice is when it isn't "everything".</summary>
    public string ExtrasSummary => SkippedComponents().Count == 0
        ? "Everything in the release is installed."
        : "Left out: " + string.Join(", ", Extras.Where(e => !e.IsOn).Select(e => e.Name)) + ".";

    /// <summary>The exact files the main button would put in the game folder, once the version is downloaded.</summary>
    public string PlannedFilesText
    {
        get
        {
            if (SelectedRelease is not { } r || !_services.Cache.IsCached(r.Tag)) return "Download the version to see its exact file list.";
            try
            {
                var files = _services.Installer.PlannedFiles(_services.Cache.ExtractedPath(r.Tag), SelectedProxy, SkippedComponents());
                return $"{files.Count} files: " + string.Join(", ", files);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { return e.Message; }
        }
    }

    private void OnExtrasChanged()
    {
        if (_loading || Extras is null) return;
        RaiseAll();
    }

    /// <summary>Greys out components the chosen version doesn't ship. Unknown until it's downloaded.</summary>
    private void UpdateExtrasAvailability()
    {
        IReadOnlyList<OptionalComponent>? shipped = null;
        if (SelectedRelease is { } r && _services.Cache.IsCached(r.Tag))
        {
            try { shipped = _services.Installer.ComponentsIn(_services.Cache.ExtractedPath(r.Tag)); }
            catch (Exception e) when (e is IOException or InvalidDataException) { /* unreadable cache: treat as unknown */ }
        }
        foreach (var e in Extras) e.InRelease = shipped is null || shipped.Contains(e.Component);
    }

    public GameEntry Entry { get; }
    public string Name => Entry.Name;
    public string Path => Entry.ExeDirectory;
    public string Initial { get; }
    public Color CoverColor { get; }
    public Color AuraColor { get; }
    public SolidColorBrush CoverBrush { get; }

    [ObservableProperty] public partial BitmapImage? Cover { get; set; }
    /// <summary>True once an image has actually loaded; until then the coloured initial shows.</summary>
    [ObservableProperty] public partial bool CoverReady { get; set; }

    [ObservableProperty] public partial GameStatus? Status { get; set; }
    [ObservableProperty] public partial bool IsRunning { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsHovered { get; set; }
    [ObservableProperty] public partial Channel SelectedChannel { get; set; }
    [ObservableProperty] public partial ReleaseInfo? SelectedRelease { get; set; }
    [ObservableProperty] public partial string SelectedProxy { get; set; }
    [ObservableProperty] public partial bool IsPinned { get; set; }

    public ObservableCollection<ReleaseInfo> AvailableReleases { get; } = [];
    public ObservableCollection<FileStatus> Files { get; } = [];
    public ObservableCollection<HistoryItem> History { get; } = [];

    public GameState State => Status?.State ?? GameState.NotInstalled;
    public InstallManifest? Manifest => Status?.Manifest;
    public bool IsInstalled => Manifest is not null;
    public bool CanAct => !IsRunning && !IsBusy && State != GameState.Unmanaged;

    public string StatusText => IsRunning ? "Running" : ShowExeWarning ? "Needs setup" : State switch
    {
        GameState.Installed => Ui.Name(Manifest!.Tag, Manifest.Channel),
        GameState.UpdateAvailable => "Update available",
        GameState.Modified => "Modified",
        GameState.Broken => "Broken",
        GameState.Unmanaged => "Manual install",
        _ => Status?.AntiCheat.Count > 0 ? "Anti-cheat" : "Not installed",
    };

    public Brush StatusBrush => Ui.Theme(IsRunning ? "TextFillColorSecondaryBrush" : ShowExeWarning ? "SystemFillColorCautionBrush" : State switch
    {
        GameState.Installed => "SystemFillColorSuccessBrush",
        GameState.UpdateAvailable => "AccentTextFillColorPrimaryBrush",
        GameState.Modified => "SystemFillColorCautionBrush",
        GameState.Broken => "SystemFillColorCriticalBrush",
        GameState.Unmanaged => "SystemFillColorCautionBrush",
        _ when Status?.AntiCheat.Count > 0 => "SystemFillColorCautionBrush",
        _ => "TextFillColorSecondaryBrush",
    });

    public string AttentionText => State switch
    {
        GameState.UpdateAvailable => $"{Ui.Name(LatestInChannel?.Tag, LatestInChannel?.Channel)} is available",
        GameState.Broken => $"Broken · {Status!.MissingCount} file{(Status.MissingCount == 1 ? "" : "s")} missing",
        GameState.Modified => $"Modified · {Status!.ModifiedCount} file{(Status.ModifiedCount == 1 ? "" : "s")} changed",
        _ => "",
    };

    public bool NeedsAttention => State is GameState.UpdateAvailable or GameState.Broken or GameState.Modified;

    public string DetailLine => Manifest is { } m
        ? $"{StatusText} · {Ui.Name(m.Tag, m.Channel)} · {m.ProxyName}"
        : StatusText;

    // ---- which exe OptiScaler sits next to -------------------------------------------------

    public bool HasExe => Entry.ExePath is not null;
    /// <summary>OptiScaler only works next to the game's own exe, not a launcher or helper.</summary>
    /// <summary>A folder the user picked by hand counts as right even without an exe in it.</summary>
    public bool ExeLooksRight => Entry.ExePath is { } p ? ExeLocator.LooksLikeGame(p) : Entry.ExeChosen;
    public string ExeName => Entry.ExePath is { } p ? System.IO.Path.GetFileName(p)
        : Entry.ExeChosen ? "Folder you chose (no game .exe found yet)" : "Not found";
    public bool CanChangeExe => !IsInstalled && !IsBusy;
    public bool ShowExeWarning => State != GameState.Unmanaged && !ExeLooksRight;
    public string ExeWarning => !HasExe
        ? "Perlica couldn't find this game's .exe. Some games keep it outside the Steam folder, installed by their own launcher. Choose it to continue."
        : IsInstalled
            ? $"OptiScaler is next to {ExeName}, which isn't the game itself, so it won't load. Uninstall, then choose the game's .exe."
            : $"{ExeName} doesn't look like the game itself. Choose the game's .exe so OptiScaler can load.";

    public bool NeedsAdmin => Status is { CanWrite: false } && State != GameState.Unmanaged;
    public string AdminText => NeedsAdmin
        ? "This game is in a protected folder (like Program Files). To change it, close Perlica, then right-click it and choose Run as administrator."
        : "";

    public string AntiCheatText => Status?.AntiCheat.Count > 0
        ? $"{string.Join(", ", Status.AntiCheat)} detected. Using OptiScaler online may get you banned."
        : "";

    public ReleaseInfo? LatestInChannel => Manifest is { } m ? _services.ReleasesFor(m.Channel).FirstOrDefault() : null;

    /// <summary>What the card's quick button does (no choices needed).</summary>
    public PrimaryKind QuickAction => !CanAct ? PrimaryKind.None : State switch
    {
        GameState.NotInstalled when ExeLooksRight => PrimaryKind.Install,
        GameState.Installed => PrimaryKind.Switch,
        GameState.UpdateAvailable => PrimaryKind.Update,
        GameState.Modified or GameState.Broken => PrimaryKind.Repair,
        _ => PrimaryKind.None,
    };

    public string QuickText => QuickAction switch
    {
        PrimaryKind.Install => "Install",
        PrimaryKind.Switch => Manifest is { } m ? $"Switch to {(m.Channel == Channel.Stable ? "Nightly" : "Stable")}" : "Switch",
        PrimaryKind.Update => "Update",
        PrimaryKind.Repair => "Repair",
        _ => "",
    };

    /// <summary>What the detail panel's main button does with the chosen channel/version/proxy.</summary>
    public PrimaryKind DetailAction => !CanAct ? PrimaryKind.None : State switch
    {
        GameState.NotInstalled when SelectedRelease is not null && ExeLooksRight => PrimaryKind.Install,
        GameState.Modified or GameState.Broken => PrimaryKind.Repair,
        GameState.Installed or GameState.UpdateAvailable when SelectedRelease is not null &&
            (SelectedRelease.Tag != Manifest!.Tag || SelectedProxy != Manifest.ProxyName || ExtrasDiffer) =>
            State == GameState.UpdateAvailable && SelectedRelease.Tag == LatestInChannel?.Tag ? PrimaryKind.Update : PrimaryKind.Switch,
        _ => PrimaryKind.None,
    };

    public string DetailText => IsRunning ? "Close the game first" : DetailAction switch
    {
        PrimaryKind.Install => $"Install {SelectedRelease!.DisplayName}",
        PrimaryKind.Update => $"Update to {SelectedRelease!.DisplayName}",
        PrimaryKind.Switch => SelectedRelease!.Tag != Manifest!.Tag ? $"Switch to {SelectedRelease.DisplayName}"
            : SelectedProxy != Manifest.ProxyName ? $"Use {SelectedProxy}"
            : "Apply file changes",
        PrimaryKind.Repair => "Repair",
        _ when State == GameState.Unmanaged => "Installed manually",
        _ when IsInstalled => "Up to date",
        _ => "No version available",
    };

    public (string Tag, Channel Channel)? RollbackTarget => Manifest is { } m ? Installer.RollbackTarget(m) : null;
    public bool HasRollback => IsInstalled && RollbackTarget is not null;
    public string RollbackText => RollbackTarget is { } t ? $"Rollback to {Ui.Name(t.Tag, t.Channel)}" : "";

    public string FilesHeader
    {
        get
        {
            if (Status is null || Files.Count == 0) return "Files";
            if (Status.MissingCount > 0) return $"Files {Files.Count} · {Status.MissingCount} missing";
            if (Status.ModifiedCount > 0) return $"Files {Files.Count} · {Status.ModifiedCount} changed";
            return $"Files {Files.Count} · All verified";
        }
    }

    public string CardLabel => $"{Name}, {StatusText}, {VersionLine}";

    /// <summary>GridView items announce ToString() to screen readers.</summary>
    public override string ToString() => CardLabel;

    [ObservableProperty] public partial bool IsSelected { get; set; }

    // ---- scanning cues (cards) ---------------------------------------------------------------

    /// <summary>Baseline "not installed, nothing to worry about" shows no pill, so the pills that do show stand out.</summary>
    public bool ShowPill => IsRunning || ShowExeWarning || State != GameState.NotInstalled || Status?.AntiCheat.Count > 0;

    public string PillText => IsRunning ? "Running" : ShowExeWarning ? "Needs setup" : State switch
    {
        GameState.Installed => "Installed",
        GameState.UpdateAvailable => "Update",
        GameState.Modified => "Modified",
        GameState.Broken => "Broken",
        GameState.Unmanaged => "Manual",
        _ => "Anti-cheat",
    };

    public string StatusGlyph => IsRunning ? "\uE768" : ShowExeWarning ? "\uE7BA" : State switch
    {
        GameState.Installed => "",
        GameState.UpdateAvailable => "",
        GameState.Modified => "",
        GameState.Broken => "",
        GameState.Unmanaged => "",
        _ when Status?.AntiCheat.Count > 0 => "",
        _ => "",
    };

    /// <summary>Second line under the name: always the same kind of fact (what is installed).</summary>
    public string VersionLine => Manifest is { } m ? $"{Ui.Name(m.Tag, m.Channel)} · {m.ProxyName}"
        : State == GameState.Unmanaged ? "Installed outside Perlica"
        : "Not installed";

    /// <summary>Games without OptiScaler are dimmed, like uninstalled games in a launcher.</summary>
    public double CoverOpacity => IsInstalled || State == GameState.Unmanaged ? 1.0 : 0.55;

    /// <summary>Quick button on hover or selection. Games needing attention already have a button in that list.</summary>
    public bool ShowQuick => CanAct && QuickAction != PrimaryKind.None && (IsHovered || IsSelected);

    /// <summary>No disabled "Up to date" button: the headline says it. The button appears once there is something to do.</summary>
    public bool ShowPrimary => DetailAction != PrimaryKind.None || IsRunning;

    // ---- facts (detail panel) -----------------------------------------------------------------

    public bool HasUpdate => State == GameState.UpdateAvailable;
    private string? _proxyMovedFrom;

    private bool ProxyTaken(string name) => !IsInstalled && File.Exists(System.IO.Path.Combine(Entry.ExeDirectory, name));

    public string ProxyHint => _proxyMovedFrom is { } taken && SelectedProxy != taken
        ? $"{taken} is already used by another mod in this folder (for example ReShade), so Perlica picked {SelectedProxy}. It's left untouched."
        : ProxyTaken(SelectedProxy)
            ? $"{SelectedProxy} already exists in this folder. Perlica will ask before replacing it."
            : ProxyNames.Describe(SelectedProxy).When;

    /// <summary>The OptiScaler file name another mod already uses here, if Perlica moved away from it.</summary>
    public string? ProxyMovedFrom => _proxyMovedFrom;
    /// <summary>Version/DLL choices only matter when Perlica can act on this game.</summary>
    public bool CanChoose => State != GameState.Unmanaged;
    /// <summary>Any OptiScaler.ini in the game folder can be edited, also from a manual install.</summary>
    public bool HasConfig => File.Exists(System.IO.Path.Combine(Entry.ExeDirectory, Installer.IniName));
    public string LatestText => LatestInChannel is { } r ? r.DisplayName : "—";

    public string LastChanged => Manifest?.History.LastOrDefault() is { } h ? Ui.HistoryDate(h) : "—";

    public string HeadlineText => IsRunning ? "Close the game to make changes"
        : IsInstalled && !ExeLooksRight ? "OptiScaler is installed in the wrong place"
        : State switch
        {
            GameState.Installed => "OptiScaler is installed and up to date",
            GameState.UpdateAvailable => $"Update available: {LatestText}",
            GameState.Modified => $"{Status!.ModifiedCount} OptiScaler file{(Status.ModifiedCount == 1 ? " was" : "s were")} changed",
            GameState.Broken => $"{Status!.MissingCount} OptiScaler file{(Status.MissingCount == 1 ? " is" : "s are")} missing",
            GameState.Unmanaged => "OptiScaler was installed without Perlica",
            _ => "OptiScaler is not installed",
        };

    /// <summary>One line under the main button that answers "what will happen?".</summary>
    public string ActionHint => DetailAction switch
    {
        PrimaryKind.Install => $"{DownloadNote}Puts {SelectedProxy} and its files next to the game's .exe.",
        PrimaryKind.Update or PrimaryKind.Switch => $"{DownloadNote}Your OptiScaler.ini settings are kept.",
        PrimaryKind.Repair => "Puts back missing or changed files. OptiScaler.ini isn't touched.",
        _ when State == GameState.Unmanaged => "Remove it by hand first, then Perlica can manage this game.",
        _ => "",
    };

    private string DownloadNote => SelectedRelease is { } r && !_services.Cache.IsCached(r.Tag) && r.AssetSize > 0
        ? $"Downloads {Ui.Size(r.AssetSize)} from GitHub. "
        : "";

    public string OptionsSummary => $"{SelectedChannel} · {SelectedRelease?.DisplayName.Replace("Stable ", "").Replace("Nightly ", "") ?? "—"} · {SelectedProxy}" + (SkippedComponents().Count > 0 ? $" · without {string.Join(", ", Extras.Where(e => !e.IsOn).Select(e => e.Name))}" : "");

    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(ShowQuick));
    partial void OnIsHoveredChanged(bool value) => OnPropertyChanged(nameof(ShowQuick));

    public void Apply(GameStatus status, bool running)
    {
        _loading = true;
        Status = status;
        IsRunning = running;
        IsPinned = status.Manifest?.Pinned ?? false;
        if (status.Manifest is { } m)
        {
            SelectedChannel = m.Channel;
            SelectedProxy = m.ProxyName;
            _proxyMovedFrom = null;
            foreach (var e in Extras) e.IsOn = !m.Skipped.Contains(e.Component.Id, StringComparer.OrdinalIgnoreCase);
        }
        else if (status.State == GameState.NotInstalled && ProxyTaken(SelectedProxy))
        {
            // another mod (often ReShade) already uses this name: pick a free one up front,
            // instead of surprising the user with a conflict after they press Install
            var free = ProxyNames.Options.Select(o => o.Name).FirstOrDefault(n => !ProxyTaken(n));
            if (free is not null) { _proxyMovedFrom = SelectedProxy; SelectedProxy = free; }
        }
        Files.Clear();
        foreach (var f in status.Files) Files.Add(f);
        History.Clear();
        foreach (var h in (status.Manifest?.History ?? []).AsEnumerable().Reverse().Take(10))
            History.Add(new HistoryItem(Ui.HistoryText(h), Ui.HistoryDate(h)));
        LoadReleases();
        _loading = false;
        RaiseAll();
    }

    public void LoadReleases()
    {
        var keep = SelectedRelease?.Tag;
        AvailableReleases.Clear();
        foreach (var r in _services.ReleasesFor(SelectedChannel)) AvailableReleases.Add(r);
        SelectedRelease =
            AvailableReleases.FirstOrDefault(r => r.Tag == keep) ??
            (Manifest is { } m && m.Channel == SelectedChannel && (m.Pinned || State == GameState.Installed)
                ? AvailableReleases.FirstOrDefault(r => r.Tag == m.Tag)
                : null) ??
            AvailableReleases.FirstOrDefault();
    }

    partial void OnSelectedChannelChanged(Channel value)
    {
        if (_loading) return;
        SelectedRelease = null;
        LoadReleases();
        RaiseAll();
    }

    partial void OnSelectedReleaseChanged(ReleaseInfo? oldValue, ReleaseInfo? newValue)
    {
        // When the panel switches games, the version ComboBox briefly loses its items and writes null back
        // into the newly shown game. Ignore that: a real choice is never "nothing" while versions exist.
        if (newValue is null && oldValue is not null && AvailableReleases.Contains(oldValue))
        {
            SelectedRelease = oldValue;
            return;
        }
        if (!_loading) RaiseAll();
    }
    partial void OnSelectedProxyChanged(string value) { if (!_loading) RaiseAll(); }
    partial void OnIsRunningChanged(bool value) { if (!_loading) RaiseAll(); }
    partial void OnIsBusyChanged(bool value) => RaiseAll();

    partial void OnIsPinnedChanged(bool value)
    {
        if (_loading || Manifest is null || Manifest.Pinned == value) return;
        try
        {
            _services.Installer.SetPinned(Entry.ExeDirectory, value);
            Manifest.Pinned = value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Window.ShowError("Couldn't change the pin", e.Message);
        }
    }

    public bool IsStable => SelectedChannel == Channel.Stable;
    public bool IsNightly => SelectedChannel == Channel.Nightly;

    public void RaiseAll()
    {
        UpdateExtrasAvailability();
        foreach (var name in new[]
                 {
                     nameof(State), nameof(Manifest), nameof(IsInstalled), nameof(CanAct), nameof(StatusText), nameof(StatusBrush),
                     nameof(AttentionText), nameof(NeedsAttention), nameof(DetailLine), nameof(AntiCheatText),
                     nameof(QuickAction), nameof(QuickText), nameof(DetailAction), nameof(DetailText), nameof(HasRollback),
                     nameof(RollbackText), nameof(FilesHeader), nameof(CardLabel), nameof(IsStable), nameof(IsNightly),
                     nameof(ShowPill), nameof(PillText), nameof(StatusGlyph), nameof(VersionLine), nameof(CoverOpacity),
                     nameof(ShowQuick), nameof(HasUpdate), nameof(LatestText), nameof(LastChanged), nameof(HeadlineText),
                     nameof(ActionHint), nameof(OptionsSummary), nameof(CanChoose), nameof(ShowPrimary), nameof(ProxyHint), nameof(NeedsAdmin), nameof(AdminText), nameof(HasConfig), nameof(Path),
                     nameof(HasExe), nameof(ExeLooksRight), nameof(ExeName), nameof(CanChangeExe), nameof(ShowExeWarning), nameof(ExeWarning),
                     nameof(ExtrasSummary), nameof(PlannedFilesText),
                 })
            OnPropertyChanged(name);
    }

    // ---- cover art: local Steam cache → Steam CDN → (hand-added games) Steam store search by name ----

    private readonly Queue<Uri> _coverQueue = new();

    private void StartCover()
    {
        var id = Entry.SteamAppId ?? (string.IsNullOrEmpty(Entry.CoverAppId) ? null : Entry.CoverAppId);
        if (Entry.SteamAppId is { } steamId && _services.SteamPath is { } steam &&
            FindLocalCover(System.IO.Path.Combine(steam, "appcache", "librarycache"), steamId) is { } file)
            _coverQueue.Enqueue(new Uri(file));
        if (id is not null)
            foreach (var url in CoverFinder.CdnUrls(id)) _coverQueue.Enqueue(new Uri(url));

        if (_coverQueue.Count > 0) NextCover();
        else if (Entry.CoverAppId is null && _services.Settings.FindCoversOnline) _ = FindCoverAsync();
    }

    private void NextCover()
    {
        if (!_coverQueue.TryDequeue(out var uri)) { Cover = null; return; }
        var image = new BitmapImage { DecodePixelWidth = 320 };
        image.ImageOpened += (_, _) => CoverReady = true;
        image.ImageFailed += (_, _) => NextCover();
        image.UriSource = uri;
        Cover = image;
    }

    private async Task FindCoverAsync()
    {
        string? id = null;
        try { id = await CoverFinder.FindSteamAppIdAsync(_services.CoverHttp, Name); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return; }
        Entry.CoverAppId = id ?? "";
        _services.Library.Save();
        if (id is null) return;
        foreach (var url in CoverFinder.CdnUrls(id)) _coverQueue.Enqueue(new Uri(url));
        NextCover();
    }

    /// <summary>
    /// Steam's portrait cover. Newer clients keep it at librarycache\&lt;appid&gt;\&lt;hash&gt;\library_600x900.jpg
    /// or library_capsule.jpg; older ones at librarycache\&lt;appid&gt;_library_600x900.jpg.
    /// </summary>
    private static string? FindLocalCover(string cache, string id)
    {
        var flat = System.IO.Path.Combine(cache, $"{id}_library_600x900.jpg");
        if (File.Exists(flat)) return flat;
        var dir = System.IO.Path.Combine(cache, id);
        if (!Directory.Exists(dir)) return null;
        try
        {
            foreach (var name in new[] { "library_600x900.jpg", "library_capsule.jpg" })
            {
                var hit = Directory.EnumerateFiles(dir, name, SearchOption.AllDirectories).FirstOrDefault();
                if (hit is not null) return hit;
            }
        }
        catch (IOException) { /* folder went away: no cover */ }
        return null;
    }
}
