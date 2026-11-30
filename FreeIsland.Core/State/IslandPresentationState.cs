namespace FreeIsland.Core.State;

public enum IslandMode
{
    Compact,
    Expanded,
    FullscreenNotch
}

/// <summary>Immutable presentation state. All mode changes go through the transition methods.</summary>
public readonly record struct IslandPresentationState(
    bool IsExpanded,
    bool IsFullscreenCompact,
    bool IsOsdActive)
{
    public IslandMode Mode => IsExpanded
        ? IslandMode.Expanded
        : IsFullscreenCompact ? IslandMode.FullscreenNotch : IslandMode.Compact;

    public IslandPresentationState Expand() => this with { IsExpanded = true };

    public IslandPresentationState Collapse() => this with { IsExpanded = false };

    public IslandPresentationState SetFullscreenCompact(bool value) =>
        this with { IsFullscreenCompact = value };

    public IslandPresentationState ShowOsd() => this with { IsOsdActive = true };

    public IslandPresentationState HideOsd() => this with { IsOsdActive = false };
}
