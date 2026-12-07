using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Perlica.Core;

namespace Perlica.App.Views;

public sealed record VersionRow(ReleaseInfo Release, string Name, string Date, string Info, bool CanDownload, bool CanDelete, string DeleteHint)
{
    /// <summary>What a screen reader announces for the row.</summary>
    public override string ToString() => $"{Name}, {Date}, {Info}";
    public string MenuLabel => $"More options for {Name}";
}

public sealed partial class VersionsPage : Page
{
    private readonly AppServices _services = App.Services;
    private Channel _channel = Channel.Stable;
    private ReleaseInfo? _hero;

    public VersionsPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e) => Render();

    private VersionRow Row(ReleaseInfo r, IReadOnlyDictionary<string, CachedVersion> cached)
    {
        var used = App.Window.Library.UsageCount(r.Tag);
        var isCached = cached.TryGetValue(r.Tag, out var c);
        var info = (isCached ? $"Downloaded · {Ui.Size(c!.SizeBytes)}" : "Not downloaded") +
                   (used > 0 ? $" · used by {used} game{(used == 1 ? "" : "s")}" : "");
        return new VersionRow(r, r.DisplayName, Ui.ReleaseDate(r.PublishedAt), info, !isCached, isCached && used == 0,
            used > 0 ? "In use by a game" : "");
    }

    private void Render()
    {
        var cached = _services.Cache.List().ToDictionary(v => v.Tag);
        var releases = _services.ReleasesFor(_channel);
        _hero = releases.FirstOrDefault();

        Hero.Visibility = Ui.Visible(_hero is not null);
        if (_hero is { } h)
        {
            var row = Row(h, cached);
            HeroBadge.Text = Ui.IsNew(h) ? "NEW · LATEST" : "LATEST";
            HeroName.Text = h.DisplayName;
            HeroDate.Text = Ui.ReleaseDate(h.PublishedAt);
            HeroInfo.Text = (h.Channel == Channel.Stable ? "Recommended for most people" : "Test build: newest fixes, may break") + " · " + row.Info;
            HeroDownload.Visibility = Ui.Visible(row.CanDownload);
            HeroNotes.Content = Markdown.Render(h.Notes);
        }

        List.ItemsSource = releases.Skip(1).Select(r => Row(r, cached)).ToList();
        CheckedText.Text = _services.ReleaseLists.TryGetValue(_channel, out var list)
            ? $"Last checked {list.CheckedAt.ToLocalTime():g}"
            : "Not checked yet";
        CacheText.Text = $"Downloads: {Ui.Size(cached.Values.Sum(v => v.SizeBytes))} · Perlica keeps {ReleaseCache.KeepUnused} unused versions";
    }

    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        await App.Window.Library.LoadReleasesAsync(force: true);
        await App.Window.Library.RefreshAllAsync();
        Render();
    }

    private void OnChannelChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        _channel = sender.SelectedItem?.Tag as string == "Nightly" ? Channel.Nightly : Channel.Stable;
        if (IsLoaded) Render();
    }

    /// <summary>Clicking an older version shows its notes in the highlighted card.</summary>
    private void OnRowClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not VersionRow row) return;
        _hero = row.Release;
        HeroBadge.Text = "SELECTED";
        HeroName.Text = row.Name;
        HeroDate.Text = row.Date;
        HeroInfo.Text = row.Info;
        HeroDownload.Visibility = Ui.Visible(row.CanDownload);
        HeroNotes.Content = Markdown.Render(row.Release.Notes);
        Hero.StartBringIntoView();
    }

    private static VersionRow? FromTag(object sender) => (sender as FrameworkElement)?.Tag as VersionRow;

    private async void OnChangelog(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender)?.Release.HtmlUrl is { Length: > 0 } url) await Windows.System.Launcher.LaunchUriAsync(new Uri(url));
    }

    private async void OnHeroGitHub(object sender, RoutedEventArgs e)
    {
        if (_hero?.HtmlUrl is { Length: > 0 } url) await Windows.System.Launcher.LaunchUriAsync(new Uri(url));
    }

    private async void OnDownload(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender) is { } row) await Download(row.Release);
    }

    private async void OnHeroDownload(object sender, RoutedEventArgs e)
    {
        if (_hero is { } r) await Download(r);
    }

    private async Task Download(ReleaseInfo release)
    {
        try
        {
            HeroDownload.IsEnabled = false;
            // show progress where the user is looking, instead of a row that still says "Not downloaded"
            var progress = new Progress<DownloadProgress>(p => HeroInfo.Text = p.Total > 0
                ? $"{p.Stage} {release.DisplayName}: {Ui.Size(p.Done)} / {Ui.Size(p.Total)}"
                : $"{p.Stage} {release.DisplayName}…");
            HeroInfo.Text = $"Starting download of {release.DisplayName}…";
            await _services.Cache.EnsureAsync(release, progress);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or ChecksumMismatchException or InvalidDataException)
        {
            App.Window.ShowError("Download failed", ex.Message);
        }
        finally
        {
            HeroDownload.IsEnabled = true;
        }
        Render();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (FromTag(sender) is not { CanDelete: true } row) return;
        _services.Cache.Delete(row.Release.Tag);
        Render();
    }

    private void OnOpenCache(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_services.Cache.Root);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_services.Cache.Root}\"") { UseShellExecute = true });
    }
}
