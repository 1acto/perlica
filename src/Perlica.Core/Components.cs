namespace Perlica.Core;

/// <summary>Files in an OptiScaler release that only some setups need. Everything else is always installed.</summary>
public sealed record OptionalComponent(string Id, string Name, string Help, IReadOnlyList<string> FileNames)
{
    public override string ToString() => Name;
}

public static class Components
{
    public const string Fakenvapi = "fakenvapi";
    public const string Nukem = "nukem";

    public static IReadOnlyList<OptionalComponent> All { get; } =
    [
        new(Fakenvapi, "fakenvapi",
            "Lets AMD and Intel cards use features built on NVIDIA Reflex: the FPS limit, XeSS frame generation and Nukem's frame generation. NVIDIA cards ignore it.",
            ["fakenvapi.dll", "fakenvapi.ini"]),
        new(Nukem, "Nukem's frame generation",
            "dlssg_to_fsr3: turns a game's DLSS frame generation into FSR frame generation. Only used when you pick Nukem's in the frame generation setting.",
            ["dlssg_to_fsr3_amd_is_better.dll"]),
    ];

    /// <summary>The component a release file belongs to, matched by file name in any folder.</summary>
    public static OptionalComponent? ForFile(string relativePath)
    {
        var name = Path.GetFileName(relativePath);
        return All.FirstOrDefault(c => c.FileNames.Contains(name, StringComparer.OrdinalIgnoreCase));
    }
}
