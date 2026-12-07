using System.ComponentModel;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Perlica.App.ViewModels;
using Perlica.Core;

namespace Perlica.App.Views;

public sealed partial class HomePage : Page
{
    private readonly AppServices _services = App.Services;
    private Channel _channel = Channel.Stable;

    public LibraryViewModel Library => App.Window.Library;

    public HomePage()
    {
        InitializeComponent();
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
        AppVersionText.Text = $"Version {version}";

        var path = Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md");
        var changelog = File.Exists(path) ? File.ReadAllText(path) : null;
        AppNotes.Content = Markdown.Render(changelog);
        NewsText.Text = Headline(changelog) ?? $"Perlica {version}";

        Library.PropertyChanged += OnLibraryChanged;
        Loaded += (_, _) =>
        {
            if (new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) HeroGlow.Begin();
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                Scroller.ChangeView(null, 0, null, disableAnimation: true);
                _shownTop = true;
            });
        };
        Unloaded += (_, _) =>
        {
            HeroGlow.Stop();
            Library.PropertyChanged -= OnLibraryChanged;
        };
    }

    /// <summary>"Perlica 0.1.0 · First preview" from the first heading and the line under it.</summary>
    private static string? Headline(string? changelog)
    {
        if (changelog is null) return null;
        var lines = changelog.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var title = lines.FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..];
        var index = title is null ? -1 : lines.FindIndex(l => l.StartsWith("# ", StringComparison.Ordinal));
        var line = index >= 0 && index + 1 < lines.Count && !lines[index + 1].StartsWith('#') && !lines[index + 1].StartsWith('-')
            ? lines[index + 1].TrimEnd('.')
            : null;
        return title is null ? null : line is null ? title : $"{title} · {line}";
    }

    /// <summary>The hero always fills exactly the first screen, so the changelog starts just below the fold.</summary>
    private void OnScrollerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Hero.Height = Math.Max(Hero.MinHeight, e.NewSize.Height);
        // links in the notes can take focus on navigation and drag the view down; always open at the top
        if (!_shownTop) Scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private bool _shownTop;

    protected override void OnNavigatedTo(NavigationEventArgs e) => RenderRelease();

    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.IsReady)) RenderRelease();
    }

    private ReleaseInfo? Current => _services.ReleasesFor(_channel).FirstOrDefault();

    private void RenderRelease()
    {
        if (Current is not { } r)
        {
            ReleaseName.Text = Library.IsReady ? "Couldn't load versions from GitHub" : "Loading…";
            ReleaseDate.Text = "";
            NewBadge.Visibility = Visibility.Collapsed;
            ReleaseNotes.Content = null;
            return;
        }
        ReleaseName.Text = r.DisplayName;
        ReleaseDate.Text = "· " + Ui.ReleaseDate(r.PublishedAt);
        NewBadge.Visibility = Ui.Visible(Ui.IsNew(r));
        ReleaseNotes.Content = Markdown.Render(r.Notes);
    }

    private void OnChannelChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        _channel = sender.SelectedItem?.Tag as string == "Nightly" ? Channel.Nightly : Channel.Stable;
        if (IsLoaded) RenderRelease();
    }

    private void OnNewsPill(object sender, RoutedEventArgs e) =>
        Changelog.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true, VerticalAlignmentRatio = 0 });

    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        CheckResult.Text = "Checking GitHub…";
        await Library.LoadReleasesAsync(force: true);
        await Library.RefreshAllAsync();
        RenderRelease();
        // say what was found, so the click visibly did something
        var stable = _services.ReleasesFor(Channel.Stable).FirstOrDefault();
        var nightly = _services.ReleasesFor(Channel.Nightly).FirstOrDefault();
        CheckResult.Text = stable is null && nightly is null
            ? "Couldn't reach GitHub. Try again later."
            : $"Newest: {stable?.DisplayName ?? "—"} · {nightly?.DisplayName ?? "—"}"
              + (Library.UpdatesCount > 0 ? $" · {Library.UpdatesCount} game(s) can update" : " · your games are up to date");
    }

    private void OnOpenLibrary(object sender, RoutedEventArgs e) => App.Window.GoTo("library");
    private void OnAllVersions(object sender, RoutedEventArgs e) => App.Window.GoTo("versions");

    private async void OnReleaseOnGitHub(object sender, RoutedEventArgs e)
    {
        if (Current is { HtmlUrl.Length: > 0 } r) await Windows.System.Launcher.LaunchUriAsync(new Uri(r.HtmlUrl));
    }
}
