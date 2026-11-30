using System.Text.RegularExpressions;

namespace FreeIsland.Core.Markdown;

public abstract record MarkdownBlock;
public sealed record MarkdownHeading(int Level, string Text) : MarkdownBlock;
public sealed record MarkdownCodeBlock(string Language, string Code) : MarkdownBlock;
public sealed record MarkdownQuote(string Text) : MarkdownBlock;
public sealed record MarkdownHorizontalRule : MarkdownBlock;
public sealed record MarkdownChecklistItem(int LineIndex, bool IsChecked, string Text, int IndentLevel = 0) : MarkdownBlock;
public sealed record MarkdownBulletItem(string Text, int IndentLevel = 0) : MarkdownBlock;
public sealed record MarkdownNumberedItem(int Number, string Text, int IndentLevel = 0) : MarkdownBlock;
public sealed record MarkdownParagraph(string Text) : MarkdownBlock;

public enum MarkdownInlineKind
{
    Text,
    Bold,
    Italic,
    Strike,
    Code,
    Link
}

public sealed record MarkdownInline(MarkdownInlineKind Kind, string Text, string? Url = null);

public static partial class MarkdownService
{
    public static int CountLines(string? text) =>
        string.IsNullOrEmpty(text) ? 0 : 1 + text.Count(character => character == '\n');

    [GeneratedRegex(@"^(#{1,3})\s+(.+)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^(\s*[-*]\s+)\[([ xX])\]\s*(.*)$")]
    private static partial Regex ChecklistRegex();

    [GeneratedRegex(@"^\s*[-*]\s+(.+)$")]
    private static partial Regex BulletRegex();

    [GeneratedRegex(@"^\s*(\d+)\.\s+(.+)$")]
    private static partial Regex NumberedRegex();

    [GeneratedRegex(@"^\s*>\s?(.*)$")]
    private static partial Regex QuoteRegex();

    [GeneratedRegex(@"^\s*([-*_])\1{2,}\s*$")]
    private static partial Regex HrRegex();

    [GeneratedRegex(
        @"`([^`]+)`|\[([^\]]+)\]\((https?://[^\s)]+)\)|\*\*(.+?)\*\*|(?<![\p{L}\p{N}_])__(?![A-Za-z][A-Za-z0-9]*__)(.+?)__(?![\p{L}\p{N}_])|~~(.+?)~~|\*(.+?)\*|(?<![\p{L}\p{N}_])_([^_\r\n]+?)_(?![\p{L}\p{N}_])|(https?://[^\s<>()]*[^\s<>()\.,!?;:])",
        RegexOptions.Compiled)]
    private static partial Regex InlineTokenRegex();

    public static IReadOnlyList<MarkdownBlock> ParseBlocks(string? markdown)
    {
        var blocks = new List<MarkdownBlock>();
        if (string.IsNullOrEmpty(markdown)) return blocks;

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        bool inCodeBlock = false;
        string codeLang = string.Empty;
        var codeLines = new List<string>();
        var paragraphLines = new List<string>();

        void FlushParagraph()
        {
            if (paragraphLines.Count == 0) return;
            blocks.Add(new MarkdownParagraph(string.Join(" ", paragraphLines)));
            paragraphLines.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            string trimmed = line.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                if (!inCodeBlock)
                {
                    inCodeBlock = true;
                    codeLang = trimmed.Length > 3 ? trimmed[3..].Trim() : string.Empty;
                    codeLines.Clear();
                }
                else
                {
                    blocks.Add(new MarkdownCodeBlock(codeLang, string.Join("\n", codeLines)));
                    inCodeBlock = false;
                    codeLang = string.Empty;
                    codeLines.Clear();
                }
                continue;
            }

            if (inCodeBlock)
            {
                codeLines.Add(line);
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph();
                continue;
            }

            if (HrRegex().IsMatch(line))
            {
                FlushParagraph();
                blocks.Add(new MarkdownHorizontalRule());
                continue;
            }

            var headingMatch = HeadingRegex().Match(line);
            if (headingMatch.Success)
            {
                FlushParagraph();
                blocks.Add(new MarkdownHeading(headingMatch.Groups[1].Value.Length, headingMatch.Groups[2].Value.Trim()));
                continue;
            }

            var checklistMatch = ChecklistRegex().Match(line);
            if (checklistMatch.Success)
            {
                FlushParagraph();
                bool isChecked = checklistMatch.Groups[2].Value is "x" or "X";
                blocks.Add(new MarkdownChecklistItem(i, isChecked, checklistMatch.Groups[3].Value, GetIndentLevel(line)));
                continue;
            }

            var bulletMatch = BulletRegex().Match(line);
            if (bulletMatch.Success)
            {
                FlushParagraph();
                blocks.Add(new MarkdownBulletItem(bulletMatch.Groups[1].Value, GetIndentLevel(line)));
                continue;
            }

            var numberedMatch = NumberedRegex().Match(line);
            if (numberedMatch.Success && int.TryParse(numberedMatch.Groups[1].Value, out int num))
            {
                FlushParagraph();
                blocks.Add(new MarkdownNumberedItem(num, numberedMatch.Groups[2].Value, GetIndentLevel(line)));
                continue;
            }

            var quoteMatch = QuoteRegex().Match(line);
            if (quoteMatch.Success)
            {
                FlushParagraph();
                blocks.Add(new MarkdownQuote(quoteMatch.Groups[1].Value));
                continue;
            }

            paragraphLines.Add(line.TrimEnd());
        }

        if (inCodeBlock)
        {
            blocks.Add(new MarkdownCodeBlock(codeLang, string.Join("\n", codeLines)));
        }
        FlushParagraph();

        return blocks;
    }

    public static IReadOnlyList<MarkdownInline> ParseInlines(string text)
    {
        var result = new List<MarkdownInline>();
        if (string.IsNullOrEmpty(text)) return result;

        int lastIndex = 0;
        foreach (Match match in InlineTokenRegex().Matches(text))
        {
            if (match.Index > lastIndex)
            {
                result.Add(new MarkdownInline(MarkdownInlineKind.Text, text[lastIndex..match.Index]));
            }

            if (match.Groups[1].Success)
            {
                result.Add(new MarkdownInline(MarkdownInlineKind.Code, match.Groups[1].Value));
            }
            else if (match.Groups[2].Success)
            {
                result.Add(new MarkdownInline(MarkdownInlineKind.Link, match.Groups[2].Value, match.Groups[3].Value));
            }
            else if (match.Groups[4].Success || match.Groups[5].Success)
            {
                string val = match.Groups[4].Success ? match.Groups[4].Value : match.Groups[5].Value;
                result.Add(new MarkdownInline(MarkdownInlineKind.Bold, val));
            }
            else if (match.Groups[6].Success)
            {
                result.Add(new MarkdownInline(MarkdownInlineKind.Strike, match.Groups[6].Value));
            }
            else if (match.Groups[7].Success || match.Groups[8].Success)
            {
                string val = match.Groups[7].Success ? match.Groups[7].Value : match.Groups[8].Value;
                result.Add(new MarkdownInline(MarkdownInlineKind.Italic, val));
            }
            else if (match.Groups[9].Success)
            {
                string url = match.Groups[9].Value;
                result.Add(new MarkdownInline(MarkdownInlineKind.Link, url, url));
            }

            lastIndex = match.Index + match.Length;
        }

        if (lastIndex < text.Length)
        {
            result.Add(new MarkdownInline(MarkdownInlineKind.Text, text[lastIndex..]));
        }

        return result;
    }

    public static string ToggleChecklistLine(string markdown, int lineIndex)
    {
        if (string.IsNullOrEmpty(markdown) || lineIndex < 0) return markdown;

        string newline = markdown.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        if (lineIndex >= lines.Length) return markdown;

        var match = ChecklistRegex().Match(lines[lineIndex]);
        if (!match.Success) return markdown;

        bool wasChecked = match.Groups[2].Value is "x" or "X";
        string marker = wasChecked ? " " : "x";
        lines[lineIndex] = $"{match.Groups[1].Value}[{marker}] {match.Groups[3].Value}";
        return string.Join(newline, lines);
    }

    /// <summary>
    /// Computes smart Enter behavior when inside a markdown list or checklist line.
    /// Returns null if normal Enter should proceed; otherwise returns the replacement
    /// (newText, newCaretIndex) to apply.
    /// </summary>
    public static (string NewText, int NewCaretIndex)? TryHandleSmartEnter(string text, int caretIndex)
    {
        if (caretIndex < 0 || caretIndex > text.Length) return null;

        int lineStart = text.LastIndexOf('\n', Math.Max(0, caretIndex - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;
        string[] allLines = text.Replace("\r\n", "\n").Split('\n');
        int currentLineIndex = 0;
        for (int i = 0; i < lineStart; i++)
            if (text[i] == '\n') currentLineIndex++;
        if (IsInsideCodeFence(allLines, currentLineIndex)) return null;

        int lineEnd = text.IndexOf('\n', caretIndex);
        if (lineEnd < 0) lineEnd = text.Length;

        string rawLine = text[lineStart..lineEnd].TrimEnd('\r');
        int posInLine = caretIndex - lineStart;
        if (posInLine < 0 || posInLine > rawLine.Length) return null;

        string prefix = string.Empty;
        string content = string.Empty;

        var checklist = ChecklistRegex().Match(rawLine);
        if (checklist.Success)
        {
            prefix = $"{checklist.Groups[1].Value}[ ] ";
            content = checklist.Groups[3].Value;
            if (posInLine < checklist.Groups[1].Length + 4) return null;
        }
        else
        {
            var bullet = Regex.Match(rawLine, @"^(\s*[-*]\s+)(.*)$");
            if (bullet.Success)
            {
                prefix = bullet.Groups[1].Value;
                content = bullet.Groups[2].Value;
                if (posInLine < prefix.Length) return null;
            }
            else
            {
                var numbered = Regex.Match(rawLine, @"^(\s*)(\d+)\.\s+(.*)$");
                if (numbered.Success && int.TryParse(numbered.Groups[2].Value, out int n))
                {
                    prefix = $"{numbered.Groups[1].Value}{n + 1}. ";
                    content = numbered.Groups[3].Value;
                    if (posInLine < numbered.Groups[1].Length + numbered.Groups[2].Length + 2) return null;
                }
                else
                {
                    return null;
                }
            }
        }

        // Pressing Enter on an empty list item exits the list cleanly
        if (string.IsNullOrWhiteSpace(content))
        {
            string updated = text[..lineStart] + text[lineEnd..];
            return (updated, lineStart);
        }

        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string insertion = newline + prefix;
        string resultText = text[..caretIndex] + insertion + text[caretIndex..];
        return (resultText, caretIndex + insertion.Length);
    }

    private static bool IsInsideCodeFence(string[] lines, int lineIndex)
    {
        bool inside = false;
        for (int i = 0; i < lineIndex; i++)
        {
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                inside = !inside;
        }
        return inside;
    }

    private static int GetIndentLevel(string line)
    {
        int columns = 0;
        foreach (char c in line)
        {
            if (!char.IsWhiteSpace(c)) break;
            columns += c == '\t' ? 4 : 1;
        }
        return columns / 2;
    }
}
