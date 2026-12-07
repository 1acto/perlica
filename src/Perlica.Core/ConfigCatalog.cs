namespace Perlica.Core;

/// <summary>A setting most people look for, with a plain name and a sentence on when to change it.</summary>
public sealed record BasicSetting(
    string Section,
    string Key,
    string Label,
    string Help,
    IReadOnlyDictionary<string, string>? OptionLabels = null);

/// <summary>
/// The short list shown in the editor's Basic view. Everything else stays under Advanced with OptiScaler's own
/// key names. Keys a version doesn't have are simply not shown.
/// </summary>
public static class ConfigCatalog
{
    private static readonly Dictionary<string, string> Upscalers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["xess"] = "XeSS",
        ["xess_12"] = "XeSS (through DX12)",
        ["fsr21"] = "FSR 2.1",
        ["fsr21_12"] = "FSR 2.1 (through DX12)",
        ["fsr22"] = "FSR 2.2",
        ["fsr22_12"] = "FSR 2.2 (through DX12)",
        ["fsr31"] = "FSR 3.1 / FSR 4",
        ["fsr31_12"] = "FSR 3.1 / FSR 4 (through DX12)",
        ["ffx"] = "FidelityFX: FSR 2.3 / 3.1",
        ["ffx_12"] = "FidelityFX: FSR 2.3 / 3.1 / 4 (through DX12)",
        ["ffx_vk"] = "FidelityFX for Vulkan",
        ["dlss"] = "DLSS (NVIDIA only)",
    };

    public static IReadOnlyList<BasicSetting> Basic { get; } =
    [
        new("Upscalers", "Dx12Upscaler", "Upscaler for DirectX 12 games",
            "What replaces the game's own upscaler. Most new games are DirectX 12. FSR 3.1 also runs FSR 4 on Radeon RX 9000 cards.",
            Upscalers),
        new("Upscalers", "Dx11Upscaler", "Upscaler for DirectX 11 games",
            "Same, for older DirectX 11 games.", Upscalers),
        new("Upscalers", "VulkanUpscaler", "Upscaler for Vulkan games",
            "Same, for games that use Vulkan.", Upscalers),
        new("FrameGen", "FGOutput", "Frame generation",
            "Adds generated frames between real ones for smoother motion, at a small cost in input lag. Off unless you pick one.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["nofg"] = "Off",
                ["fsrfg"] = "FSR frame generation",
                ["xefg"] = "XeSS frame generation",
                ["nukems"] = "Nukem's DLSS-G to FSR (needs that extra file)",
                ["dlssg"] = "DLSS frame generation (NVIDIA RTX 40 and newer)",
                ["flipmeter"] = "AMD flip metering",
            }),
        new("FrameGen", "FGInput", "Frame generation source",
            "Where frame generation gets its data. Leave on auto unless a guide for your game says otherwise.",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["nofg"] = "None",
                ["dlssg"] = "Game's DLSS frame generation",
                ["nukems"] = "Nukem's mod",
                ["fsrfg"] = "Game's FSR frame generation",
                ["fsrfg30"] = "Game's FSR 3.0 frame generation",
                ["nvngxfg"] = "Game's DLSS frame generation (through NGX)",
                ["xefg"] = "Game's XeSS frame generation",
                ["upscaler"] = "The upscaler (works in more games, may glitch the HUD)",
            }),
        new("Framerate", "FramerateLimit", "FPS limit",
            "Caps the frame rate through the game's Reflex or a replacement for it, so Reflex has to be on in the game (AMD and Intel cards need fakenvapi). Empty or 0 means no limit."),
        new("Sharpness", "OverrideSharpness", "Use my own sharpness",
            "Ignore the game's sharpening and use the amount below."),
        new("Sharpness", "Sharpness", "Sharpness amount",
            "How sharp the image looks when the setting above is on."),
        new("Spoofing", "Dxgi", "Pretend to be an NVIDIA card",
            "Lets games show DLSS options on AMD and Intel cards, which OptiScaler then replaces. Turn off if a game crashes at start."),
        new("Menu", "ShortcutKey", "Key that opens the in-game menu",
            "A Windows key code like 0x2D (Insert, used when empty) or 0x24 (Home). -1 turns the key off."),
        new("Menu", "ShowFps", "Show FPS counter", "A small frame rate counter in the corner of the game."),
        new("Plugins", "LoadReshade", "Load ReShade too",
            "Turn on if you use ReShade: rename ReShade's dll to ReShade64.dll and OptiScaler loads it for you."),
        new("Log", "LogToFile", "Write a log file", "Useful when asking for help with a game that doesn't work."),
    ];

    private static readonly Dictionary<(string, string), BasicSetting> ByKey =
        Basic.ToDictionary(b => (b.Section.ToLowerInvariant(), b.Key.ToLowerInvariant()));

    public static BasicSetting? Find(string section, string key) =>
        ByKey.GetValueOrDefault((section.ToLowerInvariant(), key.ToLowerInvariant()));

    /// <summary>Position in the Basic list, or -1.</summary>
    public static int Order(string section, string key) =>
        Find(section, key) is { } b ? Basic.ToList().IndexOf(b) : -1;
}
