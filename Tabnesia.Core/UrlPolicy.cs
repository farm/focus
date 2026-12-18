namespace Tabnesia;

/// <summary>Which addresses Tabnesia opens itself, by scheme, and which go to other apps.</summary>
static class UrlPolicy
{
    /// <summary>Links other apps may open in Tabnesia.</summary>
    public static bool IsWeb(string? scheme) => scheme?.ToLowerInvariant() is "http" or "https";

    /// <summary>A page going somewhere: true if the tab loads it itself (mailto:, tel:, intent: and the like leave the app).</summary>
    public static bool StaysInTab(string? scheme) =>
        scheme?.ToLowerInvariant() is null or "http" or "https" or "about" or "data" or "blob" or "javascript";

    /// <summary>A link picked from the long-press menu: true if it can open in a new tab.</summary>
    public static bool OpensInNewTab(string? scheme) => scheme?.ToLowerInvariant() is "http" or "https" or "data" or "about";
}
