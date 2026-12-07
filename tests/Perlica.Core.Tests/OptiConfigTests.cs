using Perlica.Core;

namespace Perlica.Core.Tests;

public class OptiConfigTests
{
    private const string Sample = """
        ; -------------------------------------------------------
        [Upscalers]
        ; -------------------------------------------------------
        ; Select Upscaler for Dx11 games
        ; fsr22 (native DX11), xess (native DX11, Arc only), ffx_12 (FSR 2.3; 3.1; 4.x), dlss - Default (auto) is fsr22
        Dx11Upscaler=auto

        ; Enables Frame Generation
        ; true or false - Default (auto) is false
        Enabled=xess

        ; Defines FG rectangle
        ; integer value - Default (auto) is whole screen
        RectLeft=auto
        RectTop=10

        ; Sharpness
        ; 0.0 to 1.0 - Default (auto) is 0.3
        Sharpness=auto

        ; Number of frames ahead
        ; From 0 to 4 - Default (auto) is 0
        Frames=auto

        ; nvngx.dll or _nvngx.dll
        NvngxPath=auto

        [Empty]
        """;

    [Fact]
    public void Reads_types_from_the_default_line()
    {
        var section = Assert.Single(OptiConfig.Parse(Sample));
        Assert.Equal("Upscalers", section.Name);
        var s = section.Settings.ToDictionary(x => x.Key);

        Assert.Equal(SettingKind.Choice, s["Dx11Upscaler"].Kind);
        Assert.Equal(["fsr22", "xess", "ffx_12", "dlss"], s["Dx11Upscaler"].Options.Select(o => o.Value));
        Assert.Equal("xess (native DX11, Arc only)", s["Dx11Upscaler"].Options[1].Label);
        Assert.Equal("fsr22", s["Dx11Upscaler"].DefaultText);
        Assert.Equal("Select Upscaler for Dx11 games", s["Dx11Upscaler"].Description);

        Assert.Equal(SettingKind.Bool, s["Enabled"].Kind);
        Assert.Equal(SettingKind.Number, s["RectLeft"].Kind);
        Assert.True(s["RectLeft"].IsInteger);
        Assert.Equal(SettingKind.Number, s["RectTop"].Kind); // shares RectLeft's comments
        Assert.Equal("10", s["RectTop"].Value);

        Assert.Equal((0.0, 1.0, false), (s["Sharpness"].Min, s["Sharpness"].Max, s["Sharpness"].IsInteger));
        Assert.Equal((0.0, 4.0, true), (s["Frames"].Min, s["Frames"].Max, s["Frames"].IsInteger));
        Assert.Equal(SettingKind.Text, s["NvngxPath"].Kind);
    }

    [Theory]
    [InlineData("Sharpness", "0.5", true)]
    [InlineData("Sharpness", "1.5", false)]
    [InlineData("Frames", "2.5", false)]
    [InlineData("Enabled", "true", true)]
    [InlineData("Enabled", "yes", false)]
    [InlineData("Dx11Upscaler", "XESS", true)]
    [InlineData("Dx11Upscaler", "foo", false)]
    [InlineData("Dx11Upscaler", "auto", true)]
    [InlineData("RectLeft", "0x2D", true)]
    [InlineData("RectLeft", "0xZZ", false)]
    [InlineData("Sharpness", "0x1", false)]
    public void Validates_values(string key, string value, bool ok)
    {
        var s = OptiConfig.Parse(Sample)[0].Settings.Single(x => x.Key == key);
        Assert.Equal(ok, OptiConfig.IsValid(s, value));
    }

    [Fact]
    public void Apply_changes_only_values()
    {
        var text = OptiConfig.Apply(Sample, [("Upscalers", "Sharpness", "0.8"), ("Upscalers", "RectTop", "")]);
        Assert.Contains("Sharpness=0.8", text);
        Assert.Contains("RectTop=auto", text);
        Assert.Contains("; Select Upscaler for Dx11 games", text);
        Assert.Equal(Sample.Split('\n').Length, text.Split('\n').Length);
    }

    [Fact]
    public void Parses_the_real_ini_if_cached()
    {
        var path = Path.Combine(AppPaths.Versions, "nightly-20261206", "files", "OptiScaler.ini");
        if (!File.Exists(path)) return;
        var sections = OptiConfig.Parse(File.ReadAllText(path));
        var all = sections.SelectMany(s => s.Settings).ToList();
        Assert.True(sections.Count > 20);
        Assert.True(all.Count > 300);
        // most keys should get a real control, not a text box
        Assert.True(all.Count(s => s.Kind != SettingKind.Text) > all.Count * 0.6);
    }

    [Fact]
    public void Basic_catalog_finds_keys_in_any_case_and_keeps_its_order()
    {
        Assert.Equal(ConfigCatalog.Basic.Count, ConfigCatalog.Basic.Select(b => (b.Section.ToLowerInvariant(), b.Key.ToLowerInvariant())).Distinct().Count());
        Assert.Equal("Upscaler for DirectX 12 games", ConfigCatalog.Find("upscalers", "DX12UPSCALER")?.Label);
        Assert.Equal(0, ConfigCatalog.Order("Upscalers", "Dx12Upscaler"));
        Assert.Equal(-1, ConfigCatalog.Order("Hotfix", "SkipFirstFrames"));
    }
}
