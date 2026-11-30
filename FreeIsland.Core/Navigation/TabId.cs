namespace FreeIsland.Core.Navigation;

public enum TabId
{
    Media,
    Shelf,
    Clips,
    Notes,
    Apps,
    System,
    Speed
}

public static class TabIdExtensions
{
    public static TabId Cycle(this TabId current, int offset)
    {
        const int count = 7;
        int index = ((int)current + offset % count + count) % count;
        return (TabId)index;
    }
}
