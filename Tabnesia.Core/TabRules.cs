namespace Tabnesia;

/// <summary>What the rules for a row of tabs need to know about one (in the app: BrowserTab).</summary>
interface ITab
{
    /// <summary>The tab that opened this one via a link/window.open, if any.</summary>
    ITab? Opener { get; }
    /// <summary>Current URL, or empty for a blank tab.</summary>
    string Url { get; }
    /// <summary>Marked by the user to be reopened on the next launch.</summary>
    bool Pinned { get; }
    /// <summary>A blank tab nothing has been loaded in yet.</summary>
    bool IsUnused { get; }
}

/// <summary>Where tabs go, which one shows next, and what the tab screen's menu offers.</summary>
static class TabRules
{
    /// <summary>
    /// Where a new tab goes. Tabs opened from a link go right after their opener (after any
    /// siblings it already opened, so they keep their order); others at the end.
    /// </summary>
    public static int InsertIndex<T>(List<T> tabs, T? opener) where T : class, ITab
    {
        if (opener is null || tabs.IndexOf(opener) is var o && o < 0)
            return tabs.Count;
        var index = o + 1;
        while (index < tabs.Count && tabs[index].Opener == opener)
            index++;
        return index;
    }

    /// <summary>
    /// The tab to show after closing the current one (already gone from <paramref name="tabs"/>,
    /// where it was at <paramref name="closedIndex"/>). Back to where the user came from: the tab
    /// that opened it, else the one they last looked at, else the neighbour on the left.
    /// </summary>
    public static int IndexAfterClose<T>(List<T> tabs, int closedIndex, T? opener, T? lastViewed) where T : class, ITab
    {
        if (opener is not null && tabs.IndexOf(opener) is var o and >= 0)
            return o;
        if (lastViewed is not null && tabs.IndexOf(lastViewed) is var l and >= 0)
            return l;
        return Math.Max(0, closedIndex - 1);
    }

    /// <summary>A blank tab to use for a typed address, the current one first; -1 if there is none.</summary>
    public static int FindBlank<T>(List<T> tabs, int current) where T : class, ITab =>
        current >= 0 && current < tabs.Count && tabs[current].IsUnused ? current : tabs.FindIndex(t => t.IsUnused);

    /// <summary>Tabs in use: blank tabs nothing has loaded in don't count.</summary>
    public static int CountUsed<T>(List<T> tabs) where T : class, ITab => tabs.Count(t => !t.IsUnused);

    /// <summary>The number on the tab button.</summary>
    public static string CounterText(int count) => count > 99 ? "∞" : count.ToString();

    // The tab screen's menu: each item is disabled when it would change nothing.
    public static bool CanCloseAll<T>(List<T> tabs) where T : class, ITab => tabs.Count > 1 || tabs.Any(t => !t.IsUnused);
    public static bool CanCloseOthers<T>(List<T> tabs) where T : class, ITab => tabs.Count > 1;
    public static bool CanPinAll<T>(List<T> tabs) where T : class, ITab => tabs.Any(t => t.Url.Length > 0 && !t.Pinned);
    public static bool CanUnpinAll<T>(List<T> tabs) where T : class, ITab => tabs.Any(t => t.Pinned);

    /// <summary>The current tab last, so closing it never shows (and loads) a tab about to close.</summary>
    public static IEnumerable<T> CloseOrder<T>(IEnumerable<T> victims, T? current) where T : class, ITab =>
        victims.OrderBy(t => t == current);
}
