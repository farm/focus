using Android.Content;

namespace Vanish;

/// <summary>
/// The one thing Vanish keeps between launches: the address and title of each tab the
/// user marked as permanent, one "url\ttitle" per line. DataWiper leaves this file alone.
/// </summary>
static class PinnedTabs
{
    public const string FileName = "pinned_tabs.txt";

    static string? lastSaved;

    static string FilePath(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, FileName);

    public static List<(string Url, string Title)> Load(Context context)
    {
        var result = new List<(string Url, string Title)>();
        try
        {
            var path = FilePath(context);
            if (File.Exists(path))
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Split('\t', 2);
                    var url = parts[0].Trim();
                    if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        result.Add((url, parts.Length > 1 ? parts[1] : ""));
                }
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Vanish", $"Could not read pinned tabs: {ex.Message}");
        }
        lastSaved = Serialize(result);
        return result;
    }

    /// <summary>
    /// Writes the pinned tabs, in tab order, then any parked entries (kept tabs closed for
    /// this session only) not already open, if anything changed since the last write.
    /// </summary>
    public static void Save(Context context, IEnumerable<BrowserTab> tabs, IEnumerable<(string Url, string Title)> parked)
    {
        var open = tabs.Where(t => t.Pinned && t.Url.Length > 0).Select(t => (t.Url, t.PageTitle)).ToList();
        var entries = open.Concat(parked.Where(p => open.All(o => o.Url != p.Url))).DistinctBy(e => e.Item1);
        var text = Serialize(entries);
        if (text == lastSaved)
            return;
        try
        {
            var path = FilePath(context);
            if (text.Length == 0)
            {
                File.Delete(path);
            }
            else
            {
                // Write then rename, so a kill mid-write can't leave a half-written list.
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                File.Move(tmp, path, overwrite: true);
            }
            lastSaved = text;
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Vanish", $"Could not save pinned tabs: {ex.Message}");
        }
    }

    static string Serialize(IEnumerable<(string Url, string Title)> entries) =>
        string.Join("\n", entries.Select(e => e.Url + "\t" + Clean(e.Title)));

    static string Clean(string title) =>
        title.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
}
