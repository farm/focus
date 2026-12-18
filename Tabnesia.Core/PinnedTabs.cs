namespace Tabnesia;

/// <summary>
/// A kept tab as stored between launches: address, title, its WebView history, and the
/// favicons of the pages in that history (page URL → base64 PNG).
/// </summary>
sealed record KeptEntry(string Url, string Title, string? History, IReadOnlyDictionary<string, string>? Icons = null);

/// <summary>
/// The one thing Tabnesia keeps between launches: each tab the user marked as permanent,
/// one "url\ttitle\thistory\ticons\ticon-urls" per line. History is the WebView's saved
/// back/forward list (base64); icons are the distinct favicons of the pages in it (base64
/// PNGs, space-separated) and icon-urls says which page uses which ("index:url", space-
/// separated). Only kept tabs' own pages get here, so nothing from other tabs survives
/// exit. DataWiper leaves this file alone.
/// </summary>
static class PinnedTabs
{
    static string? lastSaved;

    static string FilePath(string filesDir) => Path.Combine(filesDir, AppEnvironment.KeptTabsFileName);

    public static List<KeptEntry> Load(string filesDir)
    {
        var result = new List<KeptEntry>();
        try
        {
            var path = FilePath(filesDir);
            if (File.Exists(path))
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Split('\t', 5);
                    var url = parts[0].Trim();
                    if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        var history = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null;
                        var icons = parts.Length > 4 ? ParseIcons(parts[3], parts[4]) : null;
                        result.Add(new KeptEntry(url, parts.Length > 1 ? parts[1] : "", history, icons));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read pinned tabs: {ex.Message}");
        }
        lastSaved = Serialize(result);
        return result;
    }

    /// <summary>
    /// Writes the <paramref name="open"/> pinned tabs, in tab order, then any parked entries (kept
    /// tabs closed for this session only) not already open, if anything changed since the last write.
    /// </summary>
    public static void Save(string filesDir, IReadOnlyCollection<KeptEntry> open, IEnumerable<KeptEntry> parked)
    {
        var entries = open.Concat(parked.Where(p => open.All(o => o.Url != p.Url))).DistinctBy(e => e.Url);
        var text = Serialize(entries);
        if (text == lastSaved)
            return;
        try
        {
            var path = FilePath(filesDir);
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
            AppLog.Warn($"Could not save pinned tabs: {ex.Message}");
        }
    }

    static string Serialize(IEnumerable<KeptEntry> entries) =>
        string.Join("\n", entries.Select(e =>
            e.Url + "\t" + Clean(e.Title) + "\t" + (e.History ?? "") + SerializeIcons(e.Icons)));

    /// <summary>"\ticons\ticon-urls", with each distinct image stored once (pages of one site share it).</summary>
    static string SerializeIcons(IReadOnlyDictionary<string, string>? icons)
    {
        if (icons is null || icons.Count == 0)
            return "";
        var images = new List<string>();
        var index = new Dictionary<string, int>();
        var pages = new List<string>();
        foreach (var (page, image) in icons.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (page.Any(c => char.IsWhiteSpace(c)))
                continue; // can't be stored in the space-separated list (not a real page URL anyway)
            if (!index.TryGetValue(image, out var i))
            {
                i = images.Count;
                index[image] = i;
                images.Add(image);
            }
            pages.Add(i + ":" + page);
        }
        return "\t" + string.Join(" ", images) + "\t" + string.Join(" ", pages);
    }

    static Dictionary<string, string>? ParseIcons(string images, string pages)
    {
        var imageList = images.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new Dictionary<string, string>();
        foreach (var page in pages.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = page.IndexOf(':');
            if (colon > 0 && int.TryParse(page.AsSpan(0, colon), out var i) && i >= 0 && i < imageList.Length)
                result[page[(colon + 1)..]] = imageList[i];
        }
        return result.Count > 0 ? result : null;
    }

    static string Clean(string title) =>
        title.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
}
