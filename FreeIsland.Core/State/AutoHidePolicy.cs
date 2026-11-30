namespace FreeIsland.Core.State;

public static class AutoHidePolicy
{
    public static bool ShouldHide(
        bool hideFullscreen,
        bool isFullscreen,
        bool hideMaximized,
        bool isMaximized) =>
        (hideFullscreen && isFullscreen) || (hideMaximized && isMaximized);
}
