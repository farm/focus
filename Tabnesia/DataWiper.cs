using Android.Content;
using Android.Webkit;

namespace Tabnesia;

/// <summary>
/// Removes every trace of browsing: WebView profile data on disk, caches,
/// cookies, web storage, form data, HTTP auth and permission grants.
/// </summary>
static class DataWiper
{
    /// <summary>The data on disk: see <see cref="DiskWiper.Wipe"/>.</summary>
    public static void WipeDisk(Context context) => DiskWiper.Wipe(context.ApplicationInfo?.DataDir);

    /// <summary>
    /// Clears all browsing data through the WebView APIs. Safe to call while
    /// WebViews are alive (used on exit).
    /// </summary>
    public static void WipeRuntime(Context context, IEnumerable<WebView> views)
    {
        foreach (var view in views)
        {
            view.StopLoading();
            view.ClearCache(true);
            view.ClearHistory();
            view.ClearFormData();
            view.ClearSslPreferences();
            view.ClearMatches();
        }

        var cookies = CookieManager.Instance;
        if (cookies is not null)
        {
            cookies.RemoveAllCookies(null);
            cookies.RemoveSessionCookies(null);
            cookies.Flush();
        }

        WebStorage.Instance?.DeleteAllData();
        GeolocationPermissions.Instance?.ClearAll();
        WebView.ClearClientCertPreferences(null);

        var db = WebViewDatabase.GetInstance(context);
        if (db is not null && OperatingSystem.IsAndroidVersionAtLeast(26))
            db.ClearHttpAuthUsernamePassword();
    }
}
