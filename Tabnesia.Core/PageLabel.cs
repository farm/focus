namespace Tabnesia;

/// <summary>What to call a page in lists and menus.</summary>
static class PageLabel
{
    /// <summary>Whether a page gave itself a title: WebView reports the address when it didn't.</summary>
    public static bool IsTitle(string? title, string url) => !string.IsNullOrWhiteSpace(title) && title != url;

    /// <summary>The page's title, else its host, else its address.</summary>
    public static string For(string? title, string url, string? host) => IsTitle(title, url) ? title! : host ?? url;

    /// <summary>At most <paramref name="max"/> characters, ending in "…" when cut.</summary>
    public static string Shorten(string text, int max) => text.Length > max ? text[..(max - 1)].TrimEnd() + "…" : text;
}
