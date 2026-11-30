namespace FreeIsland.Core.Clips;

public sealed record ClipItem(
    string Preview,
    string FullText,
    bool IsPinned = false,
    DateTimeOffset CopiedAtUtc = default)
{
    public string TooltipText => FullText.Length <= 1000
        ? FullText
        : FullText[..1000] + " (truncated)";
}
