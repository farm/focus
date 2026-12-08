using Android.Content;
using Android.Webkit;

namespace Vanish;

/// <summary>
/// Removes every trace of browsing: WebView profile data on disk, caches,
/// cookies, web storage, form data, HTTP auth and permission grants.
/// </summary>
static class DataWiper
{
    /// <summary>
    /// Deletes WebView's on-disk profile, preferences, databases and the app cache. Call before any
    /// WebView is created in this process (Application.OnCreate), and again on
    /// exit after all WebViews are destroyed. Covers the case where the process
    /// was killed (e.g. swiped away from Recents) without a clean shutdown.
    /// </summary>
    public static void WipeDisk(Context context)
    {
        // The app keeps no data of its own, so rather than chase WebView's ever-changing
        // file names (app_webview, databases/http_auth.db, shared_prefs/AwOriginVisitLogger*,
        // cache/...), delete everything in the data dir except code and runtime files.
        var dataDir = context.ApplicationInfo?.DataDir;
        if (dataDir is null || !Directory.Exists(dataDir))
            return;

        foreach (var entry in Directory.EnumerateFileSystemEntries(dataDir))
        {
            var name = Path.GetFileName(entry);
            if (name is "lib" or "code_cache")
                continue; // native libs and ART/runtime caches: code, not browsing data
            if (name == "files")
            {
                foreach (var f in Directory.EnumerateFileSystemEntries(entry))
                {
                    // .__override__ holds Debug fast-deployment assemblies; the pinned-tab
                    // list is the one piece of state the user asked to keep; the lock switch
                    // is a developer setting (see AppLock.DisabledForDebugging).
                    var fileName = Path.GetFileName(f);
                    if (!fileName.StartsWith(".__override__", StringComparison.Ordinal) && fileName != PinnedTabs.FileName &&
                        fileName != AppLock.DebugSwitchFile)
                        TryDelete(f);
                }
                continue;
            }
            if (name == "cache")
            {
                foreach (var f in Directory.EnumerateFileSystemEntries(entry))
                    TryDelete(f);
                continue;
            }
            TryDelete(entry);
        }
    }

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

    static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Vanish", $"Could not delete {path}: {ex.Message}");
        }
    }
}
