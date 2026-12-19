namespace Tabnesia;

/// <summary>
/// The user's settings, one "key=value" per line (file name: AppEnvironment). Like the kept-tab
/// list, DataWiper leaves this file alone: it holds preferences, not browsing data.
/// </summary>
static class AppSettings
{
    const string LockKey = "lock";
    const string ThemeKey = "theme";
    const string FullScreenKey = "fullscreen";
    const string AdBlockKey = "adblock";
    const string PrivacyBlockKey = "privacy";
    const string CookieBlockKey = "cookies";

    static Dictionary<string, string>? values;
    static string? path;

    /// <summary>Ask for a fingerprint (or the device PIN) before showing tabs. On by default.</summary>
    public static bool LockEnabled
    {
        get => Get(LockKey) != "off";
        set => Set(LockKey, value ? "on" : "off");
    }

    /// <summary>Block ad requests with the built-in EasyList. On by default.</summary>
    public static bool AdBlockEnabled
    {
        get => Get(AdBlockKey) != "off";
        set => Set(AdBlockKey, value ? "on" : "off");
    }

    /// <summary>Block tracking requests with the built-in EasyPrivacy. On by default.</summary>
    public static bool PrivacyBlockEnabled
    {
        get => Get(PrivacyBlockKey) != "off";
        set => Set(PrivacyBlockKey, value ? "on" : "off");
    }

    /// <summary>Hide cookie notices with the built-in EasyList Cookie List. Off by default: opt in.</summary>
    public static bool CookieBlockEnabled
    {
        get => Get(CookieBlockKey) == "on";
        set => Set(CookieBlockKey, value ? "on" : "off");
    }

    /// <summary>Light, dark, or whatever the phone uses (the default).</summary>
    public static AppTheme Theme
    {
        get => Get(ThemeKey) switch { "light" => AppTheme.Light, "dark" => AppTheme.Dark, _ => AppTheme.System };
        set => Set(ThemeKey, value switch { AppTheme.Light => "light", AppTheme.Dark => "dark", _ => "system" });
    }

    /// <summary>Run without the phone's status bar. Off by default: opt in.</summary>
    public static bool FullScreen
    {
        get => Get(FullScreenKey) == "on";
        set => Set(FullScreenKey, value ? "on" : "off");
    }

    /// <summary>How many hits a filter list has had, all time (key: the list's key).</summary>
    public static long GetHits(string list) => long.TryParse(Get("hits." + list), out var n) ? n : 0;

    public static void SetHits(string list, long hits) => Set("hits." + list, hits.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <param name="filesDir">The app's files/ folder.</param>
    public static void Load(string filesDir)
    {
        path = System.IO.Path.Combine(filesDir, AppEnvironment.SettingsFileName);
        values = new Dictionary<string, string>();
        try
        {
            if (File.Exists(path))
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var eq = line.IndexOf('=');
                    if (eq > 0)
                        values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read settings: {ex.Message}");
        }
    }

    static string? Get(string key) => values?.GetValueOrDefault(key);

    static void Set(string key, string value)
    {
        if (values is null || path is null || Get(key) == value)
            return;
        values[key] = value;
        try
        {
            var tmp = path + ".tmp";
            File.WriteAllLines(tmp, values.Select(p => p.Key + "=" + p.Value));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not save settings: {ex.Message}");
        }
    }
}

enum AppTheme { System, Light, Dark }
