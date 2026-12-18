namespace Tabnesia;

/// <summary>Deletes every trace of browsing from the app's data folder (the WebView side: DataWiper).</summary>
static class DiskWiper
{
    /// <summary>
    /// Deletes WebView's on-disk profile, preferences, databases and the app cache. Call before any
    /// WebView is created in this process (Application.OnCreate), and again on
    /// exit after all WebViews are destroyed. Covers the case where the process
    /// was killed (e.g. swiped away from Recents) without a clean shutdown.
    /// </summary>
    public static void Wipe(string? dataDir)
    {
        // The app keeps no data of its own, so rather than chase WebView's ever-changing
        // file names (app_webview, databases/http_auth.db, shared_prefs/AwOriginVisitLogger*,
        // cache/...), delete everything in the data dir except code and runtime files.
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
                    // .__override__ holds Debug fast-deployment assemblies; kept tabs and
                    // settings are the state the user asked to keep (see AppEnvironment).
                    var fileName = Path.GetFileName(f);
                    if (!fileName.StartsWith(".__override__", StringComparison.Ordinal) && !AppEnvironment.IsKeptFile(fileName))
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
            AppLog.Warn($"Could not delete {path}: {ex.Message}");
        }
    }
}
