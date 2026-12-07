using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Perlica.Core;
using Windows.UI;

namespace Perlica.App;

/// <summary>Small helpers used from x:Bind.</summary>
public static class Ui
{
    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility Hidden(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility NotEmpty(string? value) => string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// A theme brush for the theme the window is actually showing. Application.Resources[key] alone
    /// returns the brush for the app's start-up theme, which is wrong once the user picks Light or Dark.
    /// </summary>
    public static Brush Theme(string key)
    {
        var themeKey = HighContrast.HighContrast ? "HighContrast"
            : CurrentTheme == ElementTheme.Light ? "Light" : "Default";
        return Find(Application.Current.Resources, themeKey, key) as Brush
               ?? (Brush)Application.Current.Resources[key];
    }

    private static readonly Windows.UI.ViewManagement.AccessibilitySettings HighContrast = new();

    /// <summary>The theme the window content is rendering with right now.</summary>
    public static ElementTheme CurrentTheme
    {
        get
        {
            // ActualTheme lags until the window is laid out; an explicit choice is known right away
            if (App.Window?.Content is FrameworkElement root)
                return root.RequestedTheme != ElementTheme.Default ? root.RequestedTheme : root.ActualTheme != ElementTheme.Default
                    ? root.ActualTheme
                    : Application.Current.RequestedTheme == ApplicationTheme.Light ? ElementTheme.Light : ElementTheme.Dark;
            return Application.Current.RequestedTheme == ApplicationTheme.Light ? ElementTheme.Light : ElementTheme.Dark;
        }
    }

    private static object? Find(ResourceDictionary dict, string themeKey, string key)
    {
        if (dict.ThemeDictionaries.TryGetValue(themeKey, out var theme) && theme is ResourceDictionary td &&
            td.TryGetValue(key, out var value))
            return value;
        foreach (var merged in dict.MergedDictionaries)
            if (Find(merged, themeKey, key) is { } found) return found;
        return null;
    }

    public static string FileGlyph(FileCheck check, bool backup) => backup ? "" : check switch
    {
        FileCheck.Ok => "",
        FileCheck.Edited => "",
        FileCheck.Modified => "",
        _ => "",
    };

    public static string FileLabel(FileCheck check, bool backup) => backup
        ? (check == FileCheck.Ok ? "original, restored on uninstall" : "backup missing")
        : check switch
        {
            FileCheck.Ok => "",
            FileCheck.Edited => "edited by you",
            FileCheck.Modified => "changed",
            _ => "missing",
        };

    public static Visibility FileLabelVisibility(FileCheck check, bool backup) => NotEmpty(FileLabel(check, backup));

    public static Brush FileBrush(FileCheck check) => check switch
    {
        FileCheck.Ok => Theme("SystemFillColorSuccessBrush"),
        FileCheck.Edited => Theme("TextFillColorSecondaryBrush"),
        FileCheck.Modified => Theme("SystemFillColorCautionBrush"),
        _ => Theme("SystemFillColorCriticalBrush"),
    };

    public static string HistoryText(HistoryEntry h) => h.FromTag is null
        ? $"{h.Action} {Name(h.ToTag, h.ToChannel)}"
        : $"{h.Action} {Name(h.FromTag, h.FromChannel)} → {Name(h.ToTag, h.ToChannel)}";

    public static string HistoryDate(HistoryEntry h) => h.At.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    public static string Name(string? tag, Channel? channel) => tag is null ? "" :
        channel == Channel.Nightly && tag.StartsWith("nightly-", StringComparison.Ordinal) ? "Nightly " + tag[8..] :
        channel == Channel.Stable ? "Stable " + tag : tag;

    public static string ReleaseDate(DateTimeOffset at) => at == DateTimeOffset.MinValue ? "" : at.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Released in the last 7 days.</summary>
    public static bool IsNew(ReleaseInfo r) => r.PublishedAt > DateTimeOffset.UtcNow.AddDays(-7);

    public static bool Not(bool value) => !value;
    public static bool HasText(string? value) => !string.IsNullOrEmpty(value);
    public static bool IsAction(Perlica.App.ViewModels.PrimaryKind kind) => kind != Perlica.App.ViewModels.PrimaryKind.None;

    public static string Size(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes / 1024.0 / 1024.0:0.0} MB",
    };

    /// <summary>A stable colour per game name, for placeholder covers and the aura.</summary>
    public static Color ColorFor(string name, double saturation, double lightness)
    {
        var hash = 17;
        foreach (var c in name) hash = unchecked(hash * 31 + char.ToLowerInvariant(c));
        var hue = Math.Abs(hash % 360);
        return FromHsl(hue, saturation, lightness);
    }

    public static Color FromHsl(double h, double s, double l, byte alpha = 255)
    {
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return ColorHelper.FromArgb(alpha, (byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    public static Color WithAlpha(Color c, byte a) => ColorHelper.FromArgb(a, c.R, c.G, c.B);

    /// <summary>Opens a folder in File Explorer, by full path so a stray explorer.exe elsewhere on PATH is never run.</summary>
    public static void OpenInExplorer(string folder) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{folder}\""));

    /// <summary>The app version with any pre-release label, e.g. "0.1.0-preview" (build metadata after "+" dropped).</summary>
    public static string AppVersion { get; } =
        (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
            System.Reflection.Assembly.GetExecutingAssembly())?.InformationalVersion ?? "0.0.0").Split('+')[0];
}
