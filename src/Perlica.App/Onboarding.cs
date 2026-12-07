using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Perlica.App.Views;

namespace Perlica.App;

/// <summary>
/// First-run welcome in three short steps: what Perlica does, how to use it, and the safety notes
/// the user must accept. Returns true when the user wants the guided tour afterwards.
/// </summary>
public static class Onboarding
{
    private const string OptiScalerRepo = "https://github.com/optiscaler/OptiScaler";
    private sealed record Step(string Title, Func<UIElement> Body);

    public static async Task<bool> ShowAsync(XamlRoot root)
    {
        var accept = new CheckBox { Content = "I understand. I'll only use OptiScaler in offline games." };
        var steps = new[]
        {
            new Step("Welcome to Perlica", () => Welcome()),
            new Step("How it works", () => HowItWorks()),
            new Step("Before you start", () => Safety(accept)),
        };

        var index = 0;
        var content = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 300 };
        var pager = new PipsPager { NumberOfPages = steps.Length, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        var dialog = new ContentDialog
        {
            PrimaryButtonText = "Next",
            SecondaryButtonText = "Back",
            DefaultButton = ContentDialogButton.Primary,
            Content = new StackPanel { Width = 460, Children = { content, pager } },
        };

        void Show()
        {
            dialog.Title = steps[index].Title;
            content.Content = steps[index].Body();
            pager.SelectedPageIndex = index;
            dialog.IsSecondaryButtonEnabled = index > 0;
            var last = index == steps.Length - 1;
            dialog.PrimaryButtonText = last ? "Show me around" : "Next";
            // nothing finishes the welcome until the safety box is ticked, so don't offer a way out that can't work
            dialog.CloseButtonText = last && accept.IsChecked == true ? "Skip tour" : "";
            dialog.IsPrimaryButtonEnabled = !last || accept.IsChecked == true;
        }

        accept.Checked += (_, _) => { dialog.IsPrimaryButtonEnabled = true; dialog.CloseButtonText = "Skip tour"; };
        accept.Unchecked += (_, _) => { dialog.IsPrimaryButtonEnabled = false; dialog.CloseButtonText = ""; };
        pager.SelectedIndexChanged += (_, _) =>
        {
            // only allow jumping back; the last step must be reached in order
            if (pager.SelectedPageIndex < index) { index = pager.SelectedPageIndex; Show(); }
            else pager.SelectedPageIndex = index;
        };

        var result = ContentDialogResult.None;
        dialog.Closing += (_, e) =>
        {
            if (e.Result == ContentDialogResult.Secondary) { e.Cancel = true; if (index > 0) { index--; Show(); } return; }
            if (e.Result == ContentDialogResult.Primary && index < steps.Length - 1) { e.Cancel = true; index++; Show(); return; }
            // finishing requires the safety box, whichever button closes it
            if (accept.IsChecked != true) { e.Cancel = true; index = steps.Length - 1; Show(); return; }
            result = e.Result;
        };

        Show();
        await Dialogs.ShowAsync(dialog, root);
        return result == ContentDialogResult.Primary;
    }

    private static UIElement Welcome()
    {
        var panel = new StackPanel { Spacing = 18 };
        panel.Children.Add(new LogoMark { Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left });
        panel.Children.Add(Dialogs.Text("Perlica puts OptiScaler into your games and keeps it tidy, so you can try DLSS, FSR and XeSS upscaling without copying files by hand."));
        panel.Children.Add(Feature("", "Install in two clicks", "Pick a game, press Install. Perlica downloads OptiScaler from its official GitHub."));
        panel.Children.Add(Feature("", "Switch any time", "Move between Stable and Nightly builds, update, or roll back. Your settings come along."));
        panel.Children.Add(Feature("", "Remove without a trace", "Uninstall puts the game folder back exactly as it was."));
        return panel;
    }

    private static UIElement HowItWorks()
    {
        var panel = new StackPanel { Spacing = 18 };
        panel.Children.Add(Numbered(1, "Find your game", "Steam games show up by themselves. For others, press Add game and pick the game's .exe, or drop it on the window."));
        panel.Children.Add(Numbered(2, "Install", "Hover a game and press Install, or open it to choose Stable or Nightly and how OptiScaler loads."));
        panel.Children.Add(Numbered(3, "Play", "Start the game and press Insert to open the OptiScaler menu, then pick an upscaler."));
        panel.Children.Add(Numbered(4, "Keep it up to date", "Games with a newer version or missing files appear under Needs attention, with one button to fix them."));
        return panel;
    }

    private static UIElement Safety(CheckBox accept)
    {
        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(new InfoBar
        {
            IsOpen = true,
            IsClosable = false,
            Severity = InfoBarSeverity.Warning,
            Title = "Online games",
            Message = "OptiScaler changes how a game renders. Anti-cheat in online games may see it as cheating and ban your account. Perlica warns you when it spots anti-cheat.",
        });
        panel.Children.Add(new InfoBar
        {
            IsOpen = true,
            IsClosable = false,
            Severity = InfoBarSeverity.Informational,
            Title = "Unofficial",
            Message = "Perlica is a community tool. It is not made by or affiliated with the OptiScaler team.",
        });
        panel.Children.Add(new HyperlinkButton
        {
            Content = "OptiScaler on GitHub",
            Padding = new Thickness(0),
            NavigateUri = new Uri(OptiScalerRepo),
        });
        panel.Children.Add(accept);
        return panel;
    }

    private static UIElement Feature(string glyph, string title, string text)
    {
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(8),
            Background = Ui.Theme("AccentFillColorDefaultBrush"),
            Child = new FontIcon { Glyph = glyph, FontSize = 16, Foreground = Ui.Theme("TextOnAccentFillColorPrimaryBrush") },
        };
        grid.Children.Add(icon);
        var text2 = new StackPanel { Spacing = 2 };
        text2.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        text2.Children.Add(Dialogs.Text(text, secondary: true));
        Grid.SetColumn(text2, 1);
        grid.Children.Add(text2);
        return grid;
    }

    private static UIElement Numbered(int n, string title, string text)
    {
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Top,
            BorderBrush = Ui.Theme("AccentFillColorDefaultBrush"),
            BorderThickness = new Thickness(1.5),
            Child = new TextBlock { Text = n.ToString(CultureInfo.InvariantCulture), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
        });
        var body = new StackPanel { Spacing = 2 };
        body.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        body.Children.Add(Dialogs.Text(text, secondary: true));
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return grid;
    }
}
