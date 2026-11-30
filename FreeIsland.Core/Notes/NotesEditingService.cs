namespace FreeIsland.Core.Notes;

public static class NotesEditingService
{
    public static (string Text, int CaretIndex) WrapSelection(string text, int selectionStart, int selectionLength, string marker)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(marker);
        int start = Math.Clamp(selectionStart, 0, text.Length);
        int length = Math.Clamp(selectionLength, 0, text.Length - start);
        string replacement = $"{marker}{text.Substring(start, length)}{marker}";
        string updated = text.Remove(start, length).Insert(start, replacement);
        return (updated, length == 0 ? start + marker.Length : start + replacement.Length);
    }

    public static (string Text, int CaretIndex) PrefixLine(string text, int caretIndex, string prefix)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(prefix);
        int caret = Math.Clamp(caretIndex, 0, text.Length);
        int lineStart = text.LastIndexOf('\n', Math.Max(0, caret - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;
        return (text.Insert(lineStart, prefix), caret + prefix.Length);
    }
}
