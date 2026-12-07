using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Perlica.App;

/// <summary>
/// Renders GitHub release notes for reading, not just display:
/// headings get an icon that hints at the section (fixes, new, known issues…), GitHub alerts and quotes
/// become tinted boxes, lists get accent bullets, and body text uses a comfortable line height.
/// Supports **bold**, *italic*/_italic_, `code`, [links](url) (also inside bold) and bare URLs.
/// Images, tables and HTML are dropped.
/// </summary>
public static partial class Markdown
{
    private const double BodySize = 14;
    private const double BodyLineHeight = 22;

    private interface IBlock;
    private sealed record HeadingBlock(int Level, string Text) : IBlock;
    private sealed record LineBlock(string Text, int Indent, string? Marker, bool Code) : IBlock;
    private sealed record QuoteBlock(string? Kind, List<string> Lines) : IBlock;

    public static FrameworkElement Render(string? markdown)
    {
        var root = new StackPanel { Spacing = 10 };
        if (string.IsNullOrWhiteSpace(markdown))
        {
            root.Children.Add(Dialogs.Text("No notes for this release.", secondary: true));
            return root;
        }

        RichTextBlock? text = null;
        foreach (var block in Parse(markdown))
        {
            switch (block)
            {
                case HeadingBlock h:
                    text = null;
                    root.Children.Add(Heading(h, first: root.Children.Count == 0));
                    break;
                case QuoteBlock q:
                    text = null;
                    root.Children.Add(Quote(q));
                    break;
                case LineBlock l:
                    if (text is null) { text = NewText(); root.Children.Add(text); }
                    text.Blocks.Add(Line(l));
                    break;
            }
        }
        return root;
    }

    // ---- parsing --------------------------------------------------------------------------

    private static List<IBlock> Parse(string markdown)
    {
        var blocks = new List<IBlock>();
        QuoteBlock? quote = null;
        var inCode = false;

        // a byte-order mark or zero-width space at the start hides the first "### heading"
        markdown = markdown.TrimStart('﻿', '​');
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd().TrimStart('﻿', '​');
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) { inCode = !inCode; quote = null; continue; }
            if (inCode) { blocks.Add(new LineBlock(line, 0, null, Code: true)); continue; }

            if (line.TrimStart().StartsWith('>'))
            {
                var inner = line.TrimStart();
                while (inner.StartsWith('>')) inner = inner[1..].TrimStart();
                var alert = Alert().Match(inner);
                if (quote is null || alert.Success)
                {
                    quote = new QuoteBlock(alert.Success ? alert.Groups[1].Value.ToUpperInvariant() : null, []);
                    blocks.Add(quote);
                    inner = alert.Success ? inner[alert.Length..].Trim() : inner;
                }
                inner = Clean(inner);
                if (inner.Length > 0) quote.Lines.Add(inner);
                continue;
            }
            quote = null;

            line = Clean(line);
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed is "---" or "***" || trimmed.StartsWith('|')) continue;

            var heading = HeadingRx().Match(trimmed);
            if (heading.Success) { blocks.Add(new HeadingBlock(heading.Groups[1].Value.Length, heading.Groups[2].Value)); continue; }

            var bullet = Bullet().Match(line);
            if (bullet.Success) { blocks.Add(new LineBlock(bullet.Groups[2].Value, Depth(bullet.Groups[1].Value), "•", false)); continue; }
            var numbered = Numbered().Match(line);
            if (numbered.Success) { blocks.Add(new LineBlock(numbered.Groups[3].Value, Depth(numbered.Groups[1].Value), numbered.Groups[2].Value, false)); continue; }

            blocks.Add(new LineBlock(trimmed, 0, null, false));
        }
        return blocks;
    }

    private static int Depth(string indent) => indent.Replace("\t", "  ").Length / 2;
    private static string Clean(string line) => HtmlTag().Replace(Image().Replace(line, ""), "").TrimEnd();

    // ---- building ---------------------------------------------------------------------------

    private static RichTextBlock NewText() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = false, // a selectable block grabs focus and makes its ScrollViewer jump
        FontSize = BodySize,
        LineHeight = BodyLineHeight,
    };

    private static Paragraph Line(LineBlock l)
    {
        if (l.Code)
        {
            var code = new Paragraph { Margin = new Thickness(12, 0, 0, 0), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13 };
            code.Inlines.Add(new Run { Text = l.Text });
            return code;
        }
        if (l.Marker is null)
        {
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
            AddInlines(p.Inlines, l.Text);
            return p;
        }
        var item = new Paragraph { Margin = new Thickness(20 + l.Indent * 20, 0, 0, 4), TextIndent = -16 };
        item.Inlines.Add(new Run
        {
            Text = l.Marker == "•" ? (l.Indent == 0 ? "●  " : "○  ") : l.Marker + "  ",
            Foreground = Ui.Theme("AccentTextFillColorPrimaryBrush"),
            FontSize = l.Marker == "•" ? 9 : BodySize,
            FontWeight = FontWeights.SemiBold,
        });
        AddInlines(item.Inlines, l.Text);
        return item;
    }

    private static FrameworkElement Heading(HeadingBlock h, bool first)
    {
        var grid = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, first ? 0 : 14, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var size = h.Level switch { 1 => 20.0, 2 => 17.0, _ => 15.0 };

        var badge = new Border
        {
            Width = size + 12,
            Height = size + 12,
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Ui.Theme("SubtleFillColorSecondaryBrush"),
            Child = new FontIcon { Glyph = IconFor(h.Text), FontSize = size - 3, Foreground = Ui.Theme("AccentTextFillColorPrimaryBrush") },
        };
        grid.Children.Add(badge);

        var title = new RichTextBlock { FontSize = size, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var p = new Paragraph();
        AddInlines(p.Inlines, h.Text);
        title.Blocks.Add(p);
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        return grid;
    }

    private static FrameworkElement Quote(QuoteBlock q)
    {
        var (glyph, brush, label) = q.Kind switch
        {
            "WARNING" or "CAUTION" => ("", "SystemFillColorCautionBrush", q.Kind == "WARNING" ? "Warning" : "Caution"),
            "IMPORTANT" => ("", "SystemFillColorAttentionBrush", "Important"),
            "TIP" => ("", "SystemFillColorSuccessBrush", "Tip"),
            "NOTE" => ("", "SystemFillColorAttentionBrush", "Note"),
            _ => ("", "TextFillColorSecondaryBrush", null),
        };
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0), Foreground = Ui.Theme(brush) });

        var text = NewText();
        if (label is not null)
        {
            var head = new Paragraph { Margin = new Thickness(0, 0, 0, 4) };
            head.Inlines.Add(new Run { Text = label, FontWeight = FontWeights.SemiBold, Foreground = Ui.Theme(brush) });
            text.Blocks.Add(head);
        }
        foreach (var line in q.Lines)
        {
            var bullet = Bullet().Match(line);
            text.Blocks.Add(bullet.Success ? Line(new LineBlock(bullet.Groups[2].Value, 0, "•", false)) : Line(new LineBlock(line.Trim(), 0, null, false)));
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        return new Border
        {
            Padding = new Thickness(14, 12, 14, 4),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Theme("SubtleFillColorSecondaryBrush"),
            BorderBrush = Ui.Theme(brush),
            BorderThickness = new Thickness(1),
            Child = grid,
        };
    }

    /// <summary>A small hint of what a section is about, so the eye can jump to fixes or known issues.</summary>
    private static string IconFor(string heading)
    {
        var h = heading.ToLowerInvariant();
        if (Has(h, "fix", "bug", "crash", "repair")) return "";
        if (Has(h, "known", "limit", "caution", "warning", "breaking", "issue")) return "";
        if (Has(h, "new", "feature", "add", "release", "highlight")) return "";
        if (Has(h, "change", "improv", "update", "tweak")) return "";
        if (Has(h, "download", "install", "asset")) return "";
        if (Has(h, "support", "thank", "sponsor", "credit", "donat")) return "";
        if (Has(h, "stat", "number")) return "";
        return "";
    }

    private static bool Has(string s, params string[] words) => words.Any(s.Contains);

    // ---- inline -----------------------------------------------------------------------------

    private static void AddInlines(InlineCollection inlines, string text)
    {
        var last = 0;
        foreach (Match m in Inline().Matches(text))
        {
            if (m.Index > last) inlines.Add(new Run { Text = text[last..m.Index] });
            if (m.Groups["text"].Success && Uri.TryCreate(m.Groups["url"].Value, UriKind.Absolute, out var linkUri))
                inlines.Add(Link(m.Groups["text"].Value, linkUri));
            else if (m.Groups["bare"].Success && Uri.TryCreate(m.Groups["bare"].Value.TrimEnd('.', ','), UriKind.Absolute, out var bareUri))
                inlines.Add(Link(m.Groups["bare"].Value, bareUri));
            else if (m.Groups["bold"].Success)
            {
                var span = new Bold();
                AddInlines(span.Inlines, m.Groups["bold"].Value);
                inlines.Add(span);
            }
            else if (m.Groups["it"].Success)
            {
                var span = new Italic();
                AddInlines(span.Inlines, m.Groups["it"].Value);
                inlines.Add(span);
            }
            else if (m.Groups["code"].Success)
                inlines.Add(new Run
                {
                    Text = m.Groups["code"].Value,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    Foreground = Ui.Theme("AccentTextFillColorPrimaryBrush"),
                });
            else
                inlines.Add(new Run { Text = m.Value });
            last = m.Index + m.Length;
        }
        if (last < text.Length) inlines.Add(new Run { Text = text[last..] });
    }

    private static Hyperlink Link(string text, Uri uri)
    {
        var link = new Hyperlink { NavigateUri = uri };
        link.Inlines.Add(new Run { Text = text.Replace("**", "").Replace("__", "") });
        return link;
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")] private static partial Regex HeadingRx();
    [GeneratedRegex(@"^(\s*)[-*+]\s+(.*)$")] private static partial Regex Bullet();
    [GeneratedRegex(@"^(\s*)(\d+[.)])\s+(.*)$")] private static partial Regex Numbered();
    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")] private static partial Regex Image();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex HtmlTag();
    [GeneratedRegex(@"^\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]", RegexOptions.IgnoreCase)] private static partial Regex Alert();
    [GeneratedRegex(@"\[(?<text>[^\]]+)\]\((?<url>[^)\s]+)\)|\*\*(?<bold>.+?)\*\*|__(?<bold>.+?)__|`(?<code>[^`]+)`|(?<![\w*])\*(?<it>[^*\s][^*]*?)\*(?![\w*])|(?<![\w_])_(?<it>[^_\s][^_]*?)_(?![\w_])|(?<bare>https?://[^\s)]+)")]
    private static partial Regex Inline();
}
