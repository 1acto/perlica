using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Perlica.App;

/// <summary>
/// Desktop acrylic with a much lighter tint than the stock DesktopAcrylicBackdrop,
/// so what's behind the window shows through (still blurred). <see cref="Transparency"/> goes 0–1.
/// </summary>
public sealed partial class ClearAcrylicBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _config;
    private double _transparency;
    private bool _dark = true;

    public ClearAcrylicBackdrop(double transparency) => _transparency = Math.Clamp(transparency, 0, 1);

    public double Transparency
    {
        get => _transparency;
        set { _transparency = Math.Clamp(value, 0, 1); Apply(); }
    }

    public void SetDark(bool dark) { _dark = dark; Apply(); }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        _config = GetDefaultSystemBackdropConfiguration(target, root);
        _controller = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Thin };
        Apply();
        _controller.AddSystemBackdropTarget(target);
        _controller.SetSystemBackdropConfiguration(_config);
    }

    /// <summary>
    /// We set tint and theme ourselves (<see cref="SetDark"/>). The base version throws for a custom controller
    /// ("The parameter is incorrect") whenever the theme changes.
    /// </summary>
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        _controller?.RemoveSystemBackdropTarget(target);
        _controller?.Dispose();
        _controller = null;
    }

    private void Apply()
    {
        if (_controller is null) return;
        var solid = 1 - _transparency;                  // 0 = fully see-through, 1 = like the stock backdrop
        // dark text needs a light enough surface: over a dark desktop a thin light tint turns mid-grey
        if (!_dark) solid = Math.Max(solid, 0.6);
        var tint = _dark ? Color.FromArgb(255, 0x20, 0x20, 0x20) : Color.FromArgb(255, 0xF3, 0xF3, 0xF3);
        _controller.TintColor = tint;
        _controller.FallbackColor = tint;
        _controller.TintOpacity = (float)(0.75 * solid);
        _controller.LuminosityOpacity = (float)(0.05 + 0.85 * solid);
    }
}
