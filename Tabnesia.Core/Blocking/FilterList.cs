using System.Diagnostics;
using System.Globalization;

namespace Tabnesia;

/// <summary>
/// One filter list: the copy bundled as an asset, or a newer one fetched from Settings and kept
/// in files/ under the asset's name. Parsed in the background when switched on.
/// </summary>
sealed class FilterList
{
    /// <summary>Fewer rules than this (network and element hiding) after an update means a broken download, not a list.</summary>
    const int MinRules = 10_000;

    public readonly string Name;
    /// <summary>Names the list in settings (its hit count).</summary>
    public readonly string Key;
    readonly string asset, url;
    long hits, savedHits;
    volatile Task<FilterEngine>? loading;
    Func<Stream>? bundled;
    string? downloadedPath;
    Task<UpdateResult>? updating;

    /// <summary>Tests answer the download themselves; the app leaves this null.</summary>
    internal HttpMessageHandler? DownloadHandler;

    /// <summary>Mirrors the setting, readable from any thread.</summary>
    public volatile bool Enabled;

    public FilterList(string name, string key, string asset, string url) => (Name, Key, this.asset, this.url) = (name, key, asset, url);

    /// <param name="openAsset">Opens the bundled copy, by its asset name.</param>
    /// <param name="filesDir">The app's files/ folder, where a downloaded copy is kept.</param>
    public void Init(Func<string, Stream> openAsset, string filesDir, bool enabled)
    {
        bundled = () => openAsset(asset);
        downloadedPath = Path.Combine(filesDir, AppEnvironment.FilterListFileName(asset));
        hits = savedHits = AppSettings.GetHits(Key);
        SetEnabled(enabled);
    }

    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        if (enabled)
            Preload();
    }

    void Preload()
    {
        if (loading is not null || bundled is null)
            return;
        var source = bundled;
        var downloaded = downloadedPath;
        loading = Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            using var reader = downloaded is not null && File.Exists(downloaded)
                ? new StreamReader(downloaded)
                : new StreamReader(source());
            var engine = FilterEngine.Parse(reader);
            AppLog.Info($"{Name}: {engine.Count} filters loaded in {watch.ElapsedMilliseconds} ms ({engine.Stats})");
            return engine;
        });
    }

    /// <summary>What the Settings page shows about the list in use.</summary>
    public readonly record struct ListInfo(bool Downloaded, DateTime? FetchedUtc, DateTime? ListDateUtc);

    /// <summary>A downloaded list (and when it was fetched), else the built-in one and its date.</summary>
    public ListInfo CurrentList()
    {
        try
        {
            if (downloadedPath is not null && File.Exists(downloadedPath))
                return new ListInfo(true, File.GetLastWriteTimeUtc(downloadedPath), null);
            if (bundled is not null)
            {
                using var reader = new StreamReader(bundled());
                return new ListInfo(false, null, ParseDate(LastModified(reader)));
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read {Name} info: {ex.Message}");
        }
        return new ListInfo(false, null, null);
    }

    /// <summary>The "! Last modified:" header of a list, from its first lines.</summary>
    internal static string? LastModified(TextReader reader)
    {
        for (var i = 0; i < 30 && reader.ReadLine() is { } line; i++)
        {
            const string Header = "! Last modified:";
            if (line.StartsWith(Header, StringComparison.OrdinalIgnoreCase))
                return line[Header.Length..].Trim();
        }
        return null;
    }

    // "! Last modified:" as EasyList ("11 Dec 2026 20:43 UTC") and Fanboy ("2026-12-11 11:35 UTC") write it.
    static readonly string[] DateFormats = { "d MMM yyyy HH:mm 'UTC'", "yyyy-MM-dd HH:mm 'UTC'" };

    /// <summary>A list's own date, or null when it has none we can read.</summary>
    internal static DateTime? ParseDate(string? header) =>
        DateTime.TryParseExact(header, DateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) ? date : null;

    public enum UpdateResult { Updated, UpToDate, Failed }

    /// <summary>
    /// Fetches the latest list, checks it parses into a real list, keeps it (files/, kept
    /// across launches) and switches to it. Asks only for changes since the last fetch.
    /// One at a time: a second call while one runs gets the same task.
    /// </summary>
    public Task<UpdateResult> UpdateAsync() => updating is { IsCompleted: false } running ? running : updating = Task.Run(Update);

    async Task<UpdateResult> Update()
    {
        var path = downloadedPath;
        if (path is null)
            return UpdateResult.Failed;
        try
        {
            using var http = DownloadHandler is { } handler ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(60);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (File.Exists(path))
                request.Headers.IfModifiedSince = File.GetLastWriteTimeUtc(path);
            using var response = await http.SendAsync(request).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotModified)
            {
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // checked just now
                return UpdateResult.UpToDate;
            }
            response.EnsureSuccessStatusCode();
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            // Only a list in Adblock Plus syntax that yields plenty of rules replaces the current one.
            if (!text.StartsWith("[Adblock Plus", StringComparison.Ordinal))
                throw new InvalidDataException("not an Adblock Plus list");
            var watch = Stopwatch.StartNew();
            var engine = FilterEngine.Parse(new StringReader(text));
            if (engine.Count + engine.Hiding.Count < MinRules)
                throw new InvalidDataException($"only {engine.Count + engine.Hiding.Count} rules");

            var tmp = path + ".tmp";
            await File.WriteAllTextAsync(tmp, text).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
            if (loading is not null || Enabled)
                loading = Task.FromResult(engine);
            AppLog.Info($"{Name}: list updated, {engine.Count} filters parsed in {watch.ElapsedMilliseconds} ms ({engine.Stats})");
            return UpdateResult.Updated;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"{Name} update failed: {ex.Message}");
            return UpdateResult.Failed;
        }
    }

    /// <summary>The filter that blocks this request, if the list is on and one does.</summary>
    public Filter? Match(string url, string? pageHost, RequestType type)
    {
        if (!Enabled || loading is not { } task)
            return null;
        try
        {
            // The first page may ask before the list is parsed: wait for it (this is a
            // network thread, not the UI) rather than let its ads and trackers through.
            return task.Result.Match(url, pageHost, type);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"{Name} unavailable: {ex}");
            Enabled = false;
            return null;
        }
    }

    /// <summary>Requests blocked plus elements hidden, all time. Any thread.</summary>
    public long Hits => Interlocked.Read(ref hits);

    public void Hit(int count = 1) => Interlocked.Add(ref hits, count);

    /// <summary>Starts the count again from zero, and saves that. UI thread.</summary>
    public void ResetHits()
    {
        Interlocked.Exchange(ref hits, 0);
        SaveHits();
    }

    /// <summary>Writes the count to settings if it changed. UI thread.</summary>
    public void SaveHits()
    {
        var now = Hits;
        if (now == savedHits)
            return;
        AppSettings.SetHits(Key, now);
        savedHits = now;
    }

    /// <summary>A name for this list's &lt;style&gt; element (and its custom property) that pages can't predict.</summary>
    public readonly string StyleId = "v" + Guid.NewGuid().ToString("N")[..12];
    string? lastScriptCss, lastScript, countScript;

    /// <summary>
    /// The script that counts the elements this list hides on the page that weren't counted yet (each once per
    /// page, however often it runs; nothing inside an element already hidden). Each hiding
    /// rule also sets a custom property named after the list, which children inherit: walk
    /// the page, and an element that has it starts a hidden subtree. Running the list's
    /// selectors with querySelectorAll instead takes over a second on a big list.
    /// </summary>
    public string CountScript => countScript ??=
        $"(function(){{try{{var d=document;if(!d.body||!d.getElementById('{StyleId}'))return 0;" +
        $"var k='{StyleId}n',seen=window[k];if(!seen){{seen=new WeakSet();Object.defineProperty(window,k,{{value:seen}});}}" +
        "var n=0,w=d.createTreeWalker(d.body,1,{acceptNode:function(e){" +
        $"if(!getComputedStyle(e).getPropertyValue('--{StyleId}'))return 1;" +
        "if(!seen.has(e)){seen.add(e);n++;}return 2;}});while(w.nextNode());return n;}catch(x){return 0;}})()";

    /// <summary>
    /// The script that adds this list's element hiding to a page, and how many CSS rules it adds; null
    /// when the list is off, not parsed yet, or has nothing for the page. UI thread; never waits.
    /// </summary>
    public (string Script, int Rules)? HidingScript(string url, string host)
    {
        if (!Enabled || loading is not { IsCompletedSuccessfully: true } task)
            return null;
        if (task.Result.HidingFor(url, host) is not var (css, rules))
            return null;

        if (!ReferenceEquals(css, lastScriptCss))
        {
            lastScriptCss = css;
            css = css.Replace(ElementHiding.Hide, $"{{display:none!important;--{StyleId}:1}}\n"); // marks hits for CountScript
            lastScript =
                "(function(){var d=document,p=d.head||d.documentElement;" +
                $"if(!p||d.getElementById('{StyleId}'))return;" +
                $"var s=d.createElement('style');s.id='{StyleId}';s.textContent='{JsEscape(css)}';p.appendChild(s);}})()";
        }
        return (lastScript!, rules);
    }

    /// <summary>Text for inside a single-quoted JavaScript string.</summary>
    internal static string JsEscape(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length + 64);
        foreach (var c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '\'': sb.Append("\\'"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case (char)0x2028: sb.Append("\\u2028"); break;
                case (char)0x2029: sb.Append("\\u2029"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}
