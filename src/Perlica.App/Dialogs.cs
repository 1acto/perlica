using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Perlica.Core;

namespace Perlica.App;

/// <summary>All dialogs. WinUI allows one ContentDialog at a time, so calls are queued.</summary>
public static class Dialogs
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog, XamlRoot root)
    {
        dialog.XamlRoot = root;
        dialog.RequestedTheme = (root.Content as FrameworkElement)?.RequestedTheme ?? ElementTheme.Default;
        dialog.Style ??= (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        await Gate.WaitAsync();
        try { return await dialog.ShowAsync(); }
        finally { Gate.Release(); }
    }

    public static Task<ContentDialogResult> MessageAsync(XamlRoot root, string title, string message) =>
        ShowAsync(new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            CloseButtonText = "Close",
        }, root);

    public static async Task<bool> ConfirmAsync(XamlRoot root, string title, UIElement body, string primary, bool primaryIsDefault = true)
    {
        var result = await ShowAsync(new ContentDialog
        {
            Title = title,
            Content = body,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = primaryIsDefault ? ContentDialogButton.Primary : ContentDialogButton.Close,
        }, root);
        return result == ContentDialogResult.Primary;
    }

    public static Task<bool> AntiCheatAsync(XamlRoot root, string game, IReadOnlyList<string> antiCheat) =>
        ConfirmAsync(root, "Anti-cheat detected",
            Text($"{game} uses {string.Join(", ", antiCheat)}. OptiScaler may get you banned in online modes. Only continue if you play offline."),
            "Install anyway", primaryIsDefault: false);

    /// <summary>Returns the proxy to use, "replace" to back up the existing files, or null to cancel.</summary>
    public static async Task<string?> ConflictAsync(XamlRoot root, IReadOnlyList<string> conflicts, string proxy, string? freeProxy)
    {
        var other = new RadioButton { Content = $"Use {freeProxy} instead (recommended)", IsChecked = freeProxy is not null, IsEnabled = freeProxy is not null };
        var replace = new RadioButton { Content = "Replace and back up the existing files", IsChecked = freeProxy is null };
        var proxyClash = conflicts.Contains(proxy, StringComparer.OrdinalIgnoreCase);
        var body = new StackPanel
        {
            Spacing = 12,
            MaxWidth = 440,
            Children =
            {
                Text(proxyClash
                    ? $"{proxy} already exists in this folder. Another mod (for example ReShade) may be using it."
                    : $"These files already exist: {string.Join(", ", conflicts)}"),
            },
        };
        if (proxyClash && conflicts.Count == 1) body.Children.Add(other);
        else other.IsChecked = false;
        body.Children.Add(replace);
        if (other.IsChecked != true) replace.IsChecked = true;

        var title = proxyClash ? $"{proxy} already exists" : "Files already exist";
        // the safe, recommended option is pre-selected, so Continue is the default; replacing still needs a deliberate pick
        if (!await ConfirmAsync(root, title, body, "Continue", primaryIsDefault: true)) return null;
        return other.IsChecked == true ? freeProxy : "replace";
    }

    public static ContentDialog Progress(string title, out TextBlock status, out ProgressBar bar)
    {
        status = new TextBlock { Text = "Starting…", Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] };
        bar = new ProgressBar { IsIndeterminate = true, MinWidth = 360 };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new StackPanel { Spacing = 10, Children = { bar, status } },
        };
        dialog.Closing += (_, e) => { if (e.Result == ContentDialogResult.None && dialog.Tag is not "done") e.Cancel = true; };
        return dialog;
    }

    public static void CloseProgress(ContentDialog dialog)
    {
        dialog.Tag = "done";
        dialog.Hide();
    }

    public static UIElement ResultBody(string headline, IEnumerable<string> lines, IniMergeReport? ini = null, string? tip = null)
    {
        var panel = new StackPanel { Spacing = 8, MaxWidth = 440 };
        var head = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] };
        head.Inlines.Add(new Run { Text = "✓  " + headline });
        panel.Children.Add(head);
        foreach (var line in lines) panel.Children.Add(Text(line, secondary: true));
        if (ini is not null)
        {
            if (ini.Restored.Count > 0)
                panel.Children.Add(Text($"Brought back {ini.Restored.Count} setting{(ini.Restored.Count == 1 ? "" : "s")} an earlier version didn't have: {string.Join(", ", ini.Restored)}", secondary: true));
            panel.Children.Add(Text(ini.Kept.Count == 0
                ? "You hadn't changed any OptiScaler.ini settings, so there was nothing to carry over."
                : $"Your OptiScaler.ini settings were kept ({ini.Kept.Count} changed value{(ini.Kept.Count == 1 ? "" : "s")}).", secondary: true));
            if (ini.Dropped.Count > 0)
            {
                var list = new StackPanel { Spacing = 2 };
                foreach (var d in ini.Dropped) list.Children.Add(Text($"{d.Key} = {d.Value}", secondary: true));
                panel.Children.Add(new Expander
                {
                    Header = $"Removed in the new version: {ini.Dropped.Count} key{(ini.Dropped.Count == 1 ? "" : "s")}",
                    Content = list,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                });
            }
        }
        if (tip is not null) panel.Children.Add(Text(tip));
        return panel;
    }

    public static TextBlock Text(string text, bool secondary = false)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (secondary) t.Foreground = Ui.Theme("TextFillColorSecondaryBrush");
        return t;
    }
}
