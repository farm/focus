namespace Tabnesia;

/// <summary>
/// Whether this run is a scripted test session, decided once at app start. Test sessions
/// skip the app lock (no fingerprint needed) and keep their own kept-tabs, settings and filter list
/// files, so tests start from a known state and never touch the user's real ones.
///
/// Debug builds only, and only switchable over adb (run-as works only on debuggable builds):
///   adb shell run-as app.tabnesia.browser touch files/test_session    (test session)
///   adb shell run-as app.tabnesia.browser rm files/test_session       (normal use)
/// then restart the app. Release builds always run as normal use.
/// </summary>
static class AppEnvironment
{
    public const string TestSessionMarker = "test_session";

    const string KeptTabsFile = "pinned_tabs.txt";
    const string TestKeptTabsFile = "pinned_tabs.test.txt";
    const string SettingsFile = "settings.txt";
    const string TestSettingsFile = "settings.test.txt";
    // Downloaded filter lists keep their names; a test session puts ".test" before the extension.
    static readonly string[] FilterListFiles = { "easylist.txt", "easyprivacy.txt", "fanboy-cookiemonster.txt" };

    public static bool IsTestSession { get; private set; }

    /// <summary>Call once, before anything reads kept tabs or settings.</summary>
    /// <param name="filesDir">The app's files/ folder.</param>
    /// <param name="allowTestSession">Debug builds only: whether the marker file counts at all.</param>
    public static void Init(string filesDir, bool allowTestSession)
    {
        IsTestSession = allowTestSession && File.Exists(System.IO.Path.Combine(filesDir, TestSessionMarker));
        if (IsTestSession)
            AppLog.Info("Test session: no app lock, test kept-tabs and settings files");
    }

    /// <summary>The kept-tab list for this session (files/).</summary>
    public static string KeptTabsFileName => IsTestSession ? TestKeptTabsFile : KeptTabsFile;

    /// <summary>The settings file for this session (files/).</summary>
    public static string SettingsFileName => IsTestSession ? TestSettingsFile : SettingsFile;

    /// <summary>Where this session keeps a downloaded filter list (files/), e.g. "easylist.txt".</summary>
    public static string FilterListFileName(string list) => IsTestSession ? TestName(list) : list;

    static string TestName(string list) => System.IO.Path.ChangeExtension(list, ".test" + System.IO.Path.GetExtension(list));

    /// <summary>Files in files/ that DataWiper leaves alone: both sessions' state, downloaded lists, and the marker.</summary>
    public static bool IsKeptFile(string name) =>
        name is KeptTabsFile or TestKeptTabsFile or SettingsFile or TestSettingsFile
            or TestSessionMarker || FilterListFiles.Any(list => name == list || name == TestName(list));
}
