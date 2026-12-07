using System.IO.Abstractions;
using Perlica.Core;

namespace Perlica.App;

/// <summary>Everything the UI needs from Perlica.Core, created once.</summary>
public sealed class AppServices
{
    public AppServices()
    {
        Settings = AppSettings.Load(AppPaths.Settings);
        Library = new LibraryStore(AppPaths.Library);
        Library.Load();

        var api = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        Releases = new GitHubReleaseClient(api, AppPaths.Cache);

        var download = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        download.DefaultRequestHeaders.UserAgent.ParseAdd("Perlica/0.1");
        Cache = new ReleaseCache(download, AppPaths.Versions);

        CoverHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        CoverHttp.DefaultRequestHeaders.UserAgent.ParseAdd("Perlica/0.1");

        var fs = new FileSystem();
        Installer = new Installer(fs);
        Inspector = new GameInspector(fs);
        SteamPath = OperatingSystem.IsWindows() && !AppPaths.NoSteam ? SteamScanner.FindSteamPath() : null;
    }

    public AppSettings Settings { get; }
    public LibraryStore Library { get; }
    public GitHubReleaseClient Releases { get; }
    public ReleaseCache Cache { get; }
    public Installer Installer { get; }
    public GameInspector Inspector { get; }
    public string? SteamPath { get; }
    public HttpClient CoverHttp { get; }

    public Dictionary<Channel, ReleaseList> ReleaseLists { get; } = [];

    public IReadOnlyList<ReleaseInfo> ReleasesFor(Channel channel) =>
        ReleaseLists.TryGetValue(channel, out var list) ? list.Releases : [];

    public ReleaseInfo? Find(string tag, Channel channel) =>
        ReleasesFor(channel).FirstOrDefault(r => r.Tag == tag);

    public void SaveSettings() => Settings.Save(AppPaths.Settings);
}
