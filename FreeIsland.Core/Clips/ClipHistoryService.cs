namespace FreeIsland.Core.Clips;

/// <summary>Pure clip-history rules. Storage and UI collection updates stay at the edges.</summary>
public sealed class ClipHistoryService(int maxItems = 15)
{
    public IReadOnlyList<ClipItem> Add(
        IEnumerable<ClipItem> clips,
        string text,
        DateTimeOffset copiedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(text);
        var current = clips.ToList();
        var existing = current.FirstOrDefault(clip =>
            string.Equals(clip.FullText, text, StringComparison.Ordinal));
        bool wasPinned = existing?.IsPinned ?? false;
        if (existing is not null) current.Remove(existing);

        string preview = string.Join(" ", text.Split(
            ['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
        int insertAt = wasPinned ? 0 : current.Count(clip => clip.IsPinned);
        current.Insert(insertAt, new ClipItem(preview, text, wasPinned, copiedAtUtc));
        return SortAndTrim(current);
    }

    public IReadOnlyList<ClipItem> TogglePin(IEnumerable<ClipItem> clips, string fullText)
    {
        var current = clips.ToList();
        int index = current.FindIndex(clip =>
            string.Equals(clip.FullText, fullText, StringComparison.Ordinal));
        if (index < 0) return current;

        var updated = current[index] with { IsPinned = !current[index].IsPinned };
        current.RemoveAt(index);
        int insertAt = updated.IsPinned ? 0 : current.Count(clip => clip.IsPinned);
        current.Insert(insertAt, updated);
        return SortAndTrim(current);
    }

    public IReadOnlyList<ClipItem> Remove(IEnumerable<ClipItem> clips, string fullText) =>
        clips.Where(clip => !string.Equals(clip.FullText, fullText, StringComparison.Ordinal)).ToArray();

    public IReadOnlyList<ClipItem> ClearUnpinned(IEnumerable<ClipItem> clips) =>
        clips.Where(clip => clip.IsPinned).ToArray();

    public IReadOnlyList<ClipItem> ClearAll(IEnumerable<ClipItem> clips) => [];

    public IReadOnlyList<ClipItem> Expire(
        IEnumerable<ClipItem> clips,
        int retentionDays,
        DateTimeOffset nowUtc) =>
        clips.Where(clip => !IsExpired(clip, retentionDays, nowUtc)).ToArray();

    public bool IsExpired(ClipItem clip, int retentionDays, DateTimeOffset nowUtc) =>
        retentionDays > 0 &&
        clip.CopiedAtUtc != default &&
        clip.CopiedAtUtc < nowUtc.AddDays(-retentionDays);

    public IReadOnlyList<ClipItem> SortAndTrim(IEnumerable<ClipItem> clips)
    {
        var pinned = clips.Where(clip => clip.IsPinned).ToList();
        var unpinned = clips.Where(clip => !clip.IsPinned).ToList();
        int remaining = Math.Max(0, maxItems - pinned.Count);
        if (unpinned.Count > remaining)
            unpinned.RemoveRange(remaining, unpinned.Count - remaining);
        return pinned.Concat(unpinned).ToArray();
    }
}
