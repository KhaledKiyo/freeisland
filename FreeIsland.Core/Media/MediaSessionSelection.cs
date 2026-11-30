namespace FreeIsland.Core.Media;

public sealed record MediaSessionCandidate<T>(
    T Session,
    bool IsPlaying,
    DateTimeOffset LastUpdated,
    bool IsCurrent) where T : class;

/// <summary>Pure selection policy: prefer the current playing session, then the most recently active player, then current fallback.</summary>
public static class MediaSessionSelection
{
    public static T? SelectPreferred<T>(IEnumerable<MediaSessionCandidate<T>> candidates) where T : class
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var sessions = candidates.ToArray();
        return sessions.FirstOrDefault(candidate => candidate.IsPlaying && candidate.IsCurrent)?.Session
            ?? sessions.Where(candidate => candidate.IsPlaying)
                .OrderByDescending(candidate => candidate.LastUpdated)
                .FirstOrDefault()?.Session
            ?? sessions.FirstOrDefault(candidate => candidate.IsCurrent)?.Session;
    }
}
