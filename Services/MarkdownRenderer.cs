using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FreeIsland.Core.Markdown;
using WpfCheckBox = System.Windows.Controls.CheckBox;

namespace FreeIsland.Services;

public static class MarkdownRenderer
{
    private static readonly Brush TextPrimary = BrushFrom("#E8E8E8");
    private static readonly Brush TextMuted = BrushFrom("#9A9A9A");
    private static readonly Brush CodeBg = BrushFrom("#2A2A2A");
    private static readonly Brush CodeBlockBg = BrushFrom("#131313");
    private static readonly Brush BorderSubtle = BrushFrom("#2F2F2F");
    private static readonly Brush LinkBrush = BrushFrom("#7AB4FF");
    private static readonly FontFamily UiFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily MonoFont = new("Consolas, Cascadia Mono, Courier New");

    public static FlowDocument Render(string? markdown, Action<int>? onToggleChecklist = null, double fontSize = 11.5)
    {
        double scale = fontSize / 11.5;
        var doc = new FlowDocument
        {
            FontFamily = UiFont,
            FontSize = fontSize,
            Foreground = TextPrimary,
            PagePadding = new Thickness(2, 2, 4, 2),
            TextAlignment = TextAlignment.Left
        };

        var blocks = MarkdownService.ParseBlocks(markdown);
        if (blocks.Count == 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("Nothing to preview yet. Switch to Edit to write markdown."))
            {
                Foreground = TextMuted,
                FontStyle = FontStyles.Italic,
                Margin = new Thickness(0)
            });
            return doc;
        }

        foreach (var block in blocks)
        {
            switch (block)
            {
                case MarkdownHeading h:
                    doc.Blocks.Add(BuildHeading(h, scale));
                    break;
                case MarkdownCodeBlock code:
                    doc.Blocks.Add(BuildCodeBlock(code, scale));
                    break;
                case MarkdownQuote q:
                    doc.Blocks.Add(BuildQuote(q, scale));
                    break;
                case MarkdownHorizontalRule:
                    doc.Blocks.Add(BuildHorizontalRule());
                    break;
                case MarkdownChecklistItem check:
                    doc.Blocks.Add(BuildChecklist(check, onToggleChecklist, scale));
                    break;
                case MarkdownBulletItem bullet:
                    doc.Blocks.Add(BuildListLine("•  ", bullet.Text, bullet.IndentLevel, scale));
                    break;
                case MarkdownNumberedItem numbered:
                    doc.Blocks.Add(BuildListLine($"{numbered.Number}. ", numbered.Text, numbered.IndentLevel, scale));
                    break;
                case MarkdownParagraph p:
                    var para = new Paragraph { Margin = new Thickness(0, 0, 0, 6), LineHeight = 17 * scale };
                    AppendInlines(para.Inlines, p.Text, scale);
                    doc.Blocks.Add(para);
                    break;
            }
        }

        return doc;
    }

    private static Paragraph BuildHeading(MarkdownHeading h, double scale)
    {
        double size = h.Level switch
        {
            1 => 15.5,
            2 => 13.5,
            _ => 12.2
        };

        var p = new Paragraph
        {
            FontSize = size * scale,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 2, 0, 5)
        };
        AppendInlines(p.Inlines, h.Text, scale);
        return p;
    }

    private static BlockUIContainer BuildCodeBlock(MarkdownCodeBlock code, double scale)
    {
        var border = new Border
        {
            Background = CodeBlockBg,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 2, 0, 6),
            Child = new TextBlock
            {
                Text = code.Code,
                FontFamily = MonoFont,
                FontSize = 10.8 * scale,
                Foreground = BrushFrom("#D8D8D8"),
                TextWrapping = TextWrapping.Wrap
            }
        };
        return new BlockUIContainer(border) { Margin = new Thickness(0) };
    }

    private static BlockUIContainer BuildQuote(MarkdownQuote q, double scale)
    {
        var tb = new TextBlock
        {
            FontSize = 11.5 * scale,
            Foreground = BrushFrom("#B8B8B8"),
            FontStyle = FontStyles.Italic,
            TextWrapping = TextWrapping.Wrap
        };
        AppendTextBlockInlines(tb, q.Text, scale);

        var border = new Border
        {
            BorderBrush = BrushFrom("#4E4E4E"),
            BorderThickness = new Thickness(2.5, 0, 0, 0),
            Padding = new Thickness(8, 1, 0, 1),
            Margin = new Thickness(0, 1, 0, 5),
            Child = tb
        };
        return new BlockUIContainer(border) { Margin = new Thickness(0) };
    }

    private static BlockUIContainer BuildHorizontalRule()
    {
        return new BlockUIContainer(new Border
        {
            Height = 1,
            Background = BorderSubtle,
            Margin = new Thickness(0, 5, 0, 6)
        })
        { Margin = new Thickness(0) };
    }

    private static Paragraph BuildChecklist(MarkdownChecklistItem item, Action<int>? onToggle, double scale)
    {
        var cb = new WpfCheckBox
        {
            IsChecked = item.IsChecked,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        if (onToggle is not null)
        {
            int lineIdx = item.LineIndex;
            cb.Click += (_, _) => onToggle(lineIdx);
        }

        var p = new Paragraph { Margin = new Thickness(2 + item.IndentLevel * 12, 0, 0, 4), LineHeight = 17 * scale };
        p.Inlines.Add(new InlineUIContainer(cb) { BaselineAlignment = BaselineAlignment.Center });

        var span = new Span();
        if (item.IsChecked)
        {
            span.Foreground = TextMuted;
            span.TextDecorations = TextDecorations.Strikethrough;
        }
        AppendInlines(span.Inlines, item.Text, scale);
        p.Inlines.Add(span);
        return p;
    }

    private static Paragraph BuildListLine(string marker, string text, int indentLevel, double scale)
    {
        var p = new Paragraph
        {
            Margin = new Thickness(4 + indentLevel * 12, 0, 0, 4),
            TextIndent = -10,
            Padding = new Thickness(10, 0, 0, 0),
            LineHeight = 17 * scale
        };
        p.Inlines.Add(new Run(marker) { Foreground = TextMuted });
        AppendInlines(p.Inlines, text, scale);
        return p;
    }

    private static void AppendInlines(InlineCollection target, string text, double scale)
    {
        foreach (var token in MarkdownService.ParseInlines(text))
        {
            switch (token.Kind)
            {
                case MarkdownInlineKind.Bold:
                    target.Add(new Bold(new Run(token.Text)));
                    break;
                case MarkdownInlineKind.Italic:
                    target.Add(new Italic(new Run(token.Text)));
                    break;
                case MarkdownInlineKind.Strike:
                    target.Add(new Run(token.Text) { TextDecorations = TextDecorations.Strikethrough, Foreground = TextMuted });
                    break;
                case MarkdownInlineKind.Code:
                    target.Add(new Run($" {token.Text} ")
                    {
                        FontFamily = MonoFont,
                        FontSize = 10.8 * scale,
                        Background = CodeBg,
                        Foreground = BrushFrom("#F0C674")
                    });
                    break;
                case MarkdownInlineKind.Link when token.Url is not null:
                    var link = new Hyperlink(new Run(token.Text))
                    {
                        Foreground = LinkBrush,
                        TextDecorations = TextDecorations.Underline,
                        Cursor = System.Windows.Input.Cursors.Hand
                    };
                    string url = token.Url;
                    link.Click += (_, _) => OpenUrl(url);
                    target.Add(link);
                    break;
                default:
                    target.Add(new Run(token.Text));
                    break;
            }
        }
    }

    private static void AppendTextBlockInlines(TextBlock tb, string text, double scale)
    {
        AppendInlines(tb.Inlines, text, scale);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore malformed or blocked URLs
        }
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
