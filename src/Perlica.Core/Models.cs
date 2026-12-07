using System.Text.Json.Serialization;

namespace Perlica.Core;

[JsonConverter(typeof(JsonStringEnumConverter<Channel>))]
public enum Channel { Stable, Nightly }

public enum GameState
{
    NotInstalled,
    Installed,
    UpdateAvailable,
    Modified,
    Broken,
    Unmanaged,
}

/// <summary>One OptiScaler build that can be installed.</summary>
public sealed record ReleaseInfo(
    string Tag,
    Channel Channel,
    DateTimeOffset PublishedAt,
    string AssetName,
    string AssetUrl,
    long AssetSize,
    string? Sha256,
    string Notes,
    string HtmlUrl)
{
    public string DisplayName => Channel == Channel.Nightly && Tag.StartsWith("nightly-", StringComparison.OrdinalIgnoreCase)
        ? "Nightly " + Tag["nightly-".Length..]
        : Channel == Channel.Stable ? "Stable " + Tag : Tag;
}

/// <summary>A game folder Perlica knows about.</summary>
public sealed class GameEntry
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    /// <summary>Folder that holds the game's main exe. OptiScaler goes here.</summary>
    public required string ExeDirectory { get; set; }
    public string? ExePath { get; set; }
    public string? SteamAppId { get; init; }
    public GameSource Source { get; init; }
    /// <summary>Folder used for anti-cheat and running-process checks (the whole game install).</summary>
    public string InstallRoot { get; set; } = "";
    /// <summary>Steam app id found by name for games added by hand, used only for cover art. "" = searched, none found.</summary>
    public string? CoverAppId { get; set; }
    /// <summary>The user picked the exe; rescans must not replace it.</summary>
    public bool ExeChosen { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<GameSource>))]
public enum GameSource { Steam, Manual }

public sealed record ProxyOption(string Name, string Label, string When)
{
    /// <summary>What a list item announces to a screen reader.</summary>
    public override string ToString() => $"{Name}, {Label}";
}

public static class ProxyNames
{
    public const string Default = "dxgi.dll";

    public static readonly IReadOnlyList<string> All =
    [
        "dxgi.dll", "winmm.dll", "version.dll", "dbghelp.dll", "d3d12.dll", "wininet.dll", "winhttp.dll",
    ];

    /// <summary>
    /// Plain-language guidance per proxy name, in the order to try them.
    /// Based on the OptiScaler wiki: dxgi.dll is preferred, d3d12.dll helps when DLSS still crashes.
    /// </summary>
    public static readonly IReadOnlyList<ProxyOption> Options =
    [
        new("dxgi.dll", "Recommended",
            "Start here. Works for most DirectX 11 and 12 games. ReShade and some overlays also use this name."),
        new("winmm.dll", "If dxgi.dll is taken",
            "Use when ReShade or another mod already has dxgi.dll, or the game ignores it. Also worth trying for Vulkan games."),
        new("version.dll", "General fallback",
            "Loaded early by almost every game. Try it when neither dxgi.dll nor winmm.dll works."),
        new("d3d12.dll", "DirectX 12, DLSS crashes",
            "Only for DirectX 12 games. Try it if the game crashes with DLSS while using dxgi.dll."),
        new("dbghelp.dll", "Stubborn games",
            "For games that skip the usual names, for example some with anti-tamper."),
        new("wininet.dll", "Last resort",
            "Try only when nothing above loads. Used by games that go online at start-up."),
        new("winhttp.dll", "Last resort",
            "Same as wininet.dll, for games that use the other web library."),
    ];

    public static ProxyOption Describe(string name) =>
        Options.FirstOrDefault(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? new ProxyOption(name, "", "");

    public static bool IsValid(string name) => All.Contains(name, StringComparer.OrdinalIgnoreCase);
}
