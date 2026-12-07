using Perlica.Core;

namespace Perlica.Core.Tests;

public class ReleaseTests
{
    private const string Json = """
    [
      { "tag_name": "nightly", "prerelease": true, "draft": false, "published_at": "2026-12-06T00:00:00Z", "assets": [] },
      { "tag_name": "v0.9.5", "prerelease": false, "draft": false, "published_at": "2026-11-16T00:00:00Z", "body": "notes", "html_url": "https://h",
        "assets": [
          { "name": "OptiScaler_0.9.5_pdb.7z", "browser_download_url": "https://d/pdb.7z", "size": 9 },
          { "name": "OptiScaler_0.9.5.7z", "browser_download_url": "https://d/o.7z", "size": 42, "digest": "sha256:ABCDEF" }
        ] },
      { "tag_name": "v0.9.4", "prerelease": false, "draft": false, "published_at": "2026-10-02T00:00:00Z",
        "assets": [ { "name": "OptiScaler_0.9.4.zip", "browser_download_url": "https://d/o4.zip", "size": 40 } ] },
      { "tag_name": "v1.0.0-draft", "prerelease": false, "draft": true, "assets": [] }
    ]
    """;

    [Fact]
    public void Stable_skips_prereleases_drafts_and_debug_assets()
    {
        var list = GitHubReleaseClient.ParseReleases(Json, Channel.Stable);
        Assert.Equal(["v0.9.5", "v0.9.4"], list.Select(r => r.Tag));
        Assert.Equal("https://d/o.7z", list[0].AssetUrl);
        Assert.Equal("abcdef", list[0].Sha256);
        Assert.Null(list[1].Sha256);
    }

    [Fact]
    public void Nightly_only_takes_dated_tags()
    {
        const string nightly = """
        [
          { "tag_name": "nightly-20261206", "prerelease": true, "published_at": "2026-12-06T00:00:00Z",
            "assets": [ { "name": "OptiScaler.7z", "browser_download_url": "https://d/n.7z", "size": 1 } ] },
          { "tag_name": "nightly", "prerelease": true, "published_at": "2026-12-06T00:00:00Z",
            "assets": [ { "name": "OptiScaler.7z", "browser_download_url": "https://d/x.7z", "size": 1 } ] }
        ]
        """;
        var r = Assert.Single(GitHubReleaseClient.ParseReleases(nightly, Channel.Nightly));
        Assert.Equal("Nightly 20261206", r.DisplayName);
    }

    [Theory]
    [InlineData("v0.9.5", "v0.9.4", 1)]
    [InlineData("v0.10.0", "v0.9.5", 1)]
    [InlineData("v0.9.2a", "v0.9.2", 1)]
    [InlineData("nightly-20261206", "nightly-20261205", 1)]
    [InlineData("v0.9.4", "v0.9.4", 0)]
    public void Release_order(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(ReleaseOrder.Compare(a, b)));
}

public class IniMergerTests
{
    [Fact]
    public void Without_old_defaults_nothing_is_carried()
    {
        var (text, report) = IniMerger.Merge(null, "[a]\nx=1", "[a]\nx=2");
        Assert.Equal("[a]\nx=2", text);
        Assert.Empty(report.Kept);
    }

    [Fact]
    public void Keeps_comments_and_line_endings_of_new_file()
    {
        var (text, _) = IniMerger.Merge("[a]\r\nx=1", "[a]\r\nx=5", "; hi\r\n[a]\r\nx=1\r\ny=2");
        Assert.Equal("; hi\r\n[a]\r\nx=5\r\ny=2", text);
    }

    [Fact]
    public void Set_value_adds_or_replaces()
    {
        Assert.Equal("[a]\nx=9\n[b]\ny=1", IniMerger.SetValue("[a]\nx=1\n[b]\ny=1", "a", "x", "9"));
        Assert.Equal("[a]\nx=1\nz=3\n[b]", IniMerger.SetValue("[a]\nx=1\n[b]", "a", "z", "3"));
        Assert.Equal("[a]\n[c]\nk=v", IniMerger.SetValue("[a]", "c", "k", "v"));
    }
}
