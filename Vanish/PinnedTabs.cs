using Android.Content;
using Android.OS;
using Android.Webkit;

namespace Vanish;

/// <summary>
/// A kept tab as stored between launches: address, title, its WebView history, and the
/// favicons of the pages in that history (page URL → base64 PNG).
/// </summary>
sealed record KeptEntry(string Url, string Title, string? History, IReadOnlyDictionary<string, string>? Icons = null);

/// <summary>
/// The one thing Vanish keeps between launches: each tab the user marked as permanent,
/// one "url\ttitle\thistory\ticons\ticon-urls" per line. History is the WebView's saved
/// back/forward list (base64); icons are the distinct favicons of the pages in it (base64
/// PNGs, space-separated) and icon-urls says which page uses which ("index:url", space-
/// separated). Only kept tabs' own pages get here, so nothing from other tabs survives
/// exit. DataWiper leaves this file alone.
/// </summary>
static class PinnedTabs
{
    public const string FileName = "pinned_tabs.txt";

    static string? lastSaved;

    static string FilePath(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, FileName);

    public static List<KeptEntry> Load(Context context)
    {
        var result = new List<KeptEntry>();
        try
        {
            var path = FilePath(context);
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
            Android.Util.Log.Warn("Vanish", $"Could not read pinned tabs: {ex.Message}");
        }
        lastSaved = Serialize(result);
        return result;
    }

    /// <summary>
    /// Writes the pinned tabs, in tab order, then any parked entries (kept tabs closed for
    /// this session only) not already open, if anything changed since the last write.
    /// </summary>
    public static void Save(Context context, IEnumerable<BrowserTab> tabs, IEnumerable<KeptEntry> parked)
    {
        var open = tabs.Where(t => t.Pinned && t.Url.Length > 0).Select(t => t.ToKeptEntry()).ToList();
        var entries = open.Concat(parked.Where(p => open.All(o => o.Url != p.Url))).DistinctBy(e => e.Url);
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

/// <summary>Turns a WebView's back/forward list into a string and back (via WebView.SaveState).</summary>
static class TabHistory
{
    public static string? Capture(WebView view)
    {
        try
        {
            var bundle = new Bundle();
            if (view.SaveState(bundle) is null)
                return null; // nothing to save (blank tab)
            var parcel = Parcel.Obtain()!;
            try
            {
                bundle.WriteToParcel(parcel, 0);
                return Convert.ToBase64String(parcel.Marshall()!);
            }
            finally
            {
                parcel.Recycle();
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Vanish", $"Could not save tab history: {ex.Message}");
            return null;
        }
    }

    /// <summary>Restores the list and loads its current page; false if the data can't be used (e.g. after a WebView update).</summary>
    public static bool Restore(WebView view, string history)
    {
        try
        {
            var bytes = Convert.FromBase64String(history);
            var parcel = Parcel.Obtain()!;
            try
            {
                parcel.Unmarshall(bytes, 0, bytes.Length);
                parcel.SetDataPosition(0);
                var bundle = new Bundle();
                bundle.ReadFromParcel(parcel);
                return view.RestoreState(bundle) is { Size: > 0 };
            }
            finally
            {
                parcel.Recycle();
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Vanish", $"Could not restore tab history: {ex.Message}");
            return false;
        }
    }
}

/// <summary>Favicons as small base64 PNGs, for storing with a kept tab's history.</summary>
static class FaviconData
{
    const int MaxSize = 64; // px; the rows show them at 24dp

    public static string? Encode(Android.Graphics.Bitmap icon)
    {
        try
        {
            var bitmap = icon;
            var largest = Math.Max(icon.Width, icon.Height);
            if (largest > MaxSize)
            {
                var scale = (float)MaxSize / largest;
                bitmap = Android.Graphics.Bitmap.CreateScaledBitmap(icon,
                    Math.Max(1, (int)(icon.Width * scale)), Math.Max(1, (int)(icon.Height * scale)), true)!;
            }
            using var stream = new MemoryStream();
            bitmap.Compress(Android.Graphics.Bitmap.CompressFormat.Png!, 100, stream);
            if (!ReferenceEquals(bitmap, icon))
                bitmap.Recycle();
            return Convert.ToBase64String(stream.ToArray());
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Vanish", $"Could not save a favicon: {ex.Message}");
            return null;
        }
    }

    public static Android.Graphics.Bitmap? Decode(string data)
    {
        try
        {
            var bytes = Convert.FromBase64String(data);
            return Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
