using System.Diagnostics;
using System.Text.RegularExpressions;
using Android.Content;
using Android.Webkit;

namespace Tabnesia;

/// <summary>What a request fetches, as filter options name it. A request whose type can't be
/// told for sure carries every type it might be.</summary>
[Flags]
enum RequestType
{
    None = 0,
    Script = 1 << 0,
    Image = 1 << 1,
    Stylesheet = 1 << 2,
    Xhr = 1 << 3,
    Subdocument = 1 << 4,
    Media = 1 << 5,
    Font = 1 << 6,
    Object = 1 << 7,
    WebSocket = 1 << 8,
    Ping = 1 << 9,
    Other = 1 << 10,
    /// <summary>Not a request type we ever check (pages themselves aren't filtered), only parsed.</summary>
    Document = 1 << 11,
    Popup = 1 << 12,

    AnyRequest = Script | Image | Stylesheet | Xhr | Subdocument | Media | Font | Object | WebSocket | Ping | Other,
}

/// <summary>
/// Blocks ads, trackers and cookie notices with EasyList, EasyPrivacy and the EasyList Cookie List (Adblock Plus filter syntax;
/// element hiding in ElementHiding), each switched on its own in Settings. Pages themselves are
/// never blocked, only what they load. Called from WebView's network threads.
/// </summary>
static class AdBlocker
{
    const string Tag = "Tabnesia";

    public static readonly FilterList Ads = new("EasyList", "ads", "easylist.txt", "https://easylist.to/easylist/easylist.txt");
    public static readonly FilterList Trackers = new("EasyPrivacy", "trackers", "easyprivacy.txt", "https://easylist.to/easylist/easyprivacy.txt");
    public static readonly FilterList Cookies = new("Cookie List", "cookies", "fanboy-cookiemonster.txt", "https://secure.fanboy.co.nz/fanboy-cookiemonster.txt");
    static readonly FilterList[] Lists = { Ads, Trackers, Cookies };

    static bool AnyEnabled => Ads.Enabled || Trackers.Enabled || Cookies.Enabled;

    /// <summary>Call from the UI thread once settings are loaded.</summary>
    public static void Init(Context context)
    {
        Ads.Init(context, AppSettings.AdBlockEnabled);
        Trackers.Init(context, AppSettings.PrivacyBlockEnabled);
        Cookies.Init(context, AppSettings.CookieBlockEnabled);

        // Service workers fetch outside any tab: filter those too (no page known, so
        // they count as third-party and $domain= rules don't apply).
        ServiceWorkerController.Instance.SetServiceWorkerClient(new BlockingServiceWorkerClient());
    }

    /// <summary>An empty response for a blocked request, null to let it through.</summary>
    public static WebResourceResponse? Intercept(IWebResourceRequest? request, string? pageHost)
    {
        if (!AnyEnabled || request?.Url?.ToString() is not { } url)
            return null;
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("ws", StringComparison.OrdinalIgnoreCase))
            return null;

        var type = TypeOf(request, url);
        foreach (var list in Lists)
        {
            if (list.Match(url, pageHost, type) is not { } filter)
                continue;
            list.Hit();
#if DEBUG
            Android.Util.Log.Debug(Tag, $"Blocked {type} {url} by {list.Name}: {filter.Text}");
#endif
            return new WebResourceResponse("text/plain", "utf-8", new MemoryStream(Array.Empty<byte>()));
        }
#if DEBUG
        Android.Util.Log.Verbose(Tag, $"Allowed {type} {url} on {pageHost}");
#endif
        return null;
    }

    /// <summary>
    /// Adds each list's element hiding stylesheet to the page now showing in <paramref name="view"/>.
    /// Called at several points of a page load (the document may not exist yet at the first);
    /// once a style is in, later calls do nothing. UI thread; never waits for a list.
    /// </summary>
    public static void HideElements(WebView view, string? url)
    {
        if (!AnyEnabled || url is null ||
            !url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || Android.Net.Uri.Parse(url)?.Host is not { Length: > 0 } host)
            return;
        foreach (var list in Lists)
            list.HideElements(view, url, host);
    }

    /// <summary>
    /// Counts what each list's stylesheet hides once the page has loaded, and again a few
    /// seconds later for what scripts add after (cookie notices often come late). UI thread.
    /// </summary>
    public static void CountHidden(WebView view, string? url)
    {
        if (!AnyEnabled || url is null)
            return;
        foreach (var list in Lists)
            list.CountHidden(view);
        view.PostDelayed(() =>
        {
            if (view.Url == url)
                foreach (var list in Lists)
                    list.CountHidden(view);
        }, 5000);
    }

    /// <summary>Keeps each list's hit count in settings. UI thread.</summary>
    public static void SaveHits()
    {
        foreach (var list in Lists)
            list.SaveHits();
    }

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

    internal sealed class JsResult(Action<string?> action) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => action(value?.ToString());
    }

    /// <summary>
    /// WebView doesn't say what a request is for. Sec-Fetch-Dest does, when present; otherwise
    /// guess from the Accept header and the file extension, and when that fails too, allow every
    /// type the request might be.
    /// </summary>
    static RequestType TypeOf(IWebResourceRequest request, string url)
    {
        string? dest = null, accept = null;
        bool ping = false, preflight = false, contentType = false;
        if (request.RequestHeaders is { } headers)
        {
            foreach (var (key, value) in headers)
            {
                if (key.Equals("Sec-Fetch-Dest", StringComparison.OrdinalIgnoreCase))
                    dest = value;
                else if (key.Equals("Accept", StringComparison.OrdinalIgnoreCase))
                    accept = value;
                else if (key.Equals("Ping-From", StringComparison.OrdinalIgnoreCase) || key.Equals("Ping-To", StringComparison.OrdinalIgnoreCase))
                    ping = true;
                else if (key.Equals("Access-Control-Request-Method", StringComparison.OrdinalIgnoreCase))
                    preflight = true;
                else if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    contentType = true;
            }
        }

        if (url.StartsWith("ws", StringComparison.OrdinalIgnoreCase))
            return RequestType.WebSocket;
        // WebView doesn't always pass Sec-Fetch-Dest on. Without it, a CORS preflight (OPTIONS), a
        // request that sets its own Content-Type, or one for a .json file can only be a script's
        // fetch() or XMLHttpRequest. Taking those for any type let ||brightline.tv^$~xmlhttprequest
        // block CNN's player config, and the player asked again hundreds of times a second.
        if (preflight)
            return RequestType.Xhr;

        switch (dest)
        {
            case "script": case "worker": case "sharedworker": case "serviceworker": return RequestType.Script;
            case "image": return RequestType.Image;
            case "style": return RequestType.Stylesheet;
            case "iframe": case "frame": return RequestType.Subdocument;
            case "font": return RequestType.Font;
            case "audio": case "video": case "track": return RequestType.Media;
            case "object": case "embed": return RequestType.Object;
            // fetch(), XMLHttpRequest and pings all say "empty", and only a hyperlink ping says it
            // is one (Ping-From / Ping-To). Taking every fetch for a possible ping let $ping rules
            // block ordinary requests, such as the AWS WAF check IMDb needs before it shows anything.
            // The rest are xmlhttprequest only, as uBlock Origin types them, so rules that spare
            // scripts' requests ($~xmlhttprequest) spare them here too.
            case "empty": return ping ? RequestType.Ping : RequestType.Xhr;
        }

        if (accept is not null)
        {
            if (accept.StartsWith("text/css", StringComparison.Ordinal))
                return RequestType.Stylesheet;
            if (accept.StartsWith("image/", StringComparison.Ordinal))
                return RequestType.Image;
            if (accept.StartsWith("text/html", StringComparison.Ordinal))
                return RequestType.Subdocument;
        }
        if (contentType && dest is null)
            return RequestType.Xhr;

        var path = request.Url?.Path ?? "";
        var dot = path.LastIndexOf('.');
        var ext = dot >= 0 && dot > path.LastIndexOf('/') ? path[(dot + 1)..].ToLowerInvariant() : "";
        return ext switch
        {
            "js" or "mjs" => RequestType.Script,
            "json" => RequestType.Xhr,
            "css" => RequestType.Stylesheet,
            "png" or "jpg" or "jpeg" or "gif" or "webp" or "avif" or "svg" or "ico" or "bmp" => RequestType.Image,
            "woff" or "woff2" or "ttf" or "otf" or "eot" => RequestType.Font,
            "mp4" or "webm" or "m3u8" or "mp3" or "m4a" or "ogg" or "ts" or "vtt" => RequestType.Media,
            _ => (ping ? RequestType.Ping : 0) | RequestType.Script | RequestType.Xhr | RequestType.Media | RequestType.Font | RequestType.Other,
        };
    }

    sealed class BlockingServiceWorkerClient : ServiceWorkerClient
    {
        public override WebResourceResponse? ShouldInterceptRequest(IWebResourceRequest? request) => Intercept(request, null);
    }
}

/// <summary>
/// One filter list: the copy bundled as an asset, or a newer one fetched from Settings and kept
/// in files/ under the asset's name. Parsed in the background when switched on.
/// </summary>
sealed class FilterList
{
    const string Tag = "Tabnesia";
    /// <summary>Fewer rules than this (network and element hiding) after an update means a broken download, not a list.</summary>
    const int MinRules = 10_000;

    public readonly string Name;
    /// <summary>Names the list in settings (its hit count).</summary>
    public readonly string Key;
    readonly string asset, url;
    long hits, savedHits;
    volatile Task<FilterEngine>? loading;
    Android.Content.Res.AssetManager? assets;
    string? downloadedPath;
    Task<UpdateResult>? updating;

    /// <summary>Mirrors the setting, readable from any thread.</summary>
    public volatile bool Enabled;

    public FilterList(string name, string key, string asset, string url) => (Name, Key, this.asset, this.url) = (name, key, asset, url);

    public void Init(Context context, bool enabled)
    {
        assets = context.Assets;
        downloadedPath = System.IO.Path.Combine(context.FilesDir!.AbsolutePath, AppEnvironment.FilterListFileName(asset));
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
        if (loading is not null || assets is null)
            return;
        var source = assets;
        var downloaded = downloadedPath;
        loading = Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            using var reader = downloaded is not null && File.Exists(downloaded)
                ? new StreamReader(downloaded)
                : new StreamReader(source.Open(asset));
            var engine = FilterEngine.Parse(reader);
            Android.Util.Log.Info(Tag, $"{Name}: {engine.Count} filters loaded in {watch.ElapsedMilliseconds} ms ({engine.Stats})");
            return engine;
        });
    }

    /// <summary>What the Settings page shows about the list in use.</summary>
    public readonly record struct ListInfo(bool Downloaded, DateTime? FetchedUtc, string? ListDate);

    /// <summary>A downloaded list (and when it was fetched), else the built-in one and its date.</summary>
    public ListInfo CurrentList()
    {
        try
        {
            if (downloadedPath is not null && File.Exists(downloadedPath))
                return new ListInfo(true, File.GetLastWriteTimeUtc(downloadedPath), null);
            if (assets is not null)
            {
                using var reader = new StreamReader(assets.Open(asset));
                return new ListInfo(false, null, LastModified(reader));
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn(Tag, $"Could not read {Name} info: {ex.Message}");
        }
        return new ListInfo(false, null, null);
    }

    /// <summary>The "! Last modified:" header of a list, from its first lines.</summary>
    static string? LastModified(TextReader reader)
    {
        for (var i = 0; i < 30 && reader.ReadLine() is { } line; i++)
        {
            const string Header = "! Last modified:";
            if (line.StartsWith(Header, StringComparison.OrdinalIgnoreCase))
                return line[Header.Length..].Trim();
        }
        return null;
    }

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
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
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
            Android.Util.Log.Info(Tag, $"{Name}: list updated, {engine.Count} filters parsed in {watch.ElapsedMilliseconds} ms ({engine.Stats})");
            return UpdateResult.Updated;
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn(Tag, $"{Name} update failed: {ex.Message}");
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
            Android.Util.Log.Warn(Tag, $"{Name} unavailable: {ex}");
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

    /// <summary>
    /// Counts the elements this list hides on the page that weren't counted yet (each once per
    /// page, however often this runs; nothing inside an element already hidden). Each hiding
    /// rule also sets a custom property named after the list, which children inherit: walk
    /// the page, and an element that has it starts a hidden subtree. Running the list's
    /// selectors with querySelectorAll instead takes over a second on a big list. UI thread.
    /// </summary>
    public void CountHidden(WebView view)
    {
        if (!Enabled)
            return;
        countScript ??=
            $"(function(){{try{{var d=document;if(!d.body||!d.getElementById('{styleId}'))return 0;" +
            $"var k='{styleId}n',seen=window[k];if(!seen){{seen=new WeakSet();Object.defineProperty(window,k,{{value:seen}});}}" +
            "var n=0,w=d.createTreeWalker(d.body,1,{acceptNode:function(e){" +
            $"if(!getComputedStyle(e).getPropertyValue('--{styleId}'))return 1;" +
            "if(!seen.has(e)){seen.add(e);n++;}return 2;}});while(w.nextNode());return n;}catch(x){return 0;}})()";
#if DEBUG
        var watch = Stopwatch.StartNew();
#endif
        view.EvaluateJavascript(countScript, new AdBlocker.JsResult(result =>
        {
            if (int.TryParse(result, out var n) && n > 0)
                Hit(n);
#if DEBUG
            Android.Util.Log.Debug(Tag, $"{Name} counted {result} newly hidden in {watch.ElapsedMilliseconds} ms, {Hits} hits so far");
#endif
        }));
    }

    /// <summary>A name for this list's &lt;style&gt; element (and its custom property) that pages can't predict.</summary>
    readonly string styleId = "v" + Guid.NewGuid().ToString("N")[..12];
    string? lastScriptCss, lastScript, countScript;

    /// <summary>Adds this list's element hiding for <paramref name="host"/>, if the list is on and parsed.</summary>
    public void HideElements(WebView view, string url, string host)
    {
        if (!Enabled || loading is not { IsCompletedSuccessfully: true } task)
            return;
        if (task.Result.HidingFor(url, host) is not var (css, rules))
            return;

        if (!ReferenceEquals(css, lastScriptCss))
        {
            lastScriptCss = css;
            css = css.Replace(ElementHiding.Hide, $"{{display:none!important;--{styleId}:1}}\n"); // marks hits for CountHidden
            lastScript =
                "(function(){var d=document,p=d.head||d.documentElement;" +
                $"if(!p||d.getElementById('{styleId}'))return;" +
                $"var s=d.createElement('style');s.id='{styleId}';s.textContent='{AdBlocker.JsEscape(css)}';p.appendChild(s);}})()";
        }
        view.EvaluateJavascript(lastScript!, null);
#if DEBUG
        // Every rule should survive parsing; fewer means a group had a selector WebView rejects.
        // Then how many elements the rules hide right now.
        var check = $"(function(){{var s=document.getElementById('{styleId}');if(!s||!s.sheet)return'none';var r=s.sheet.cssRules,n=0;" +
            "for(var i=0;i<r.length;i++)n+=document.querySelectorAll(r[i].selectorText).length;return r.length+' parsed, '+n+' elements hidden'})()";
        view.EvaluateJavascript(check, new AdBlocker.JsResult(result =>
            Android.Util.Log.Debug(Tag, $"{Name} hiding on {host}: {rules} rules ({css.Length} chars): {result}")));
#endif
    }
}

[Flags]
enum HidingException
{
    Generic = 1,
    Specific = 2,
    All = Generic | Specific,
}

/// <summary>One network filter rule.</summary>
sealed class Filter
{
    public required string Text;
    public string Pattern = "";
    public Regex? Regex;
    public bool Exception, Important, MatchCase, HostAnchor, StartAnchor, EndAnchor;
    /// <summary>For @@...$generichide / $specifichide / $elemhide: which element hiding the page
    /// opts out of. Such a rule says nothing about requests.</summary>
    public HidingException HideException;
    public RequestType Types = RequestType.AnyRequest;
    public bool? ThirdParty;
    public string[]? Domains, NotDomains;

    static readonly Regex OptionsText = new(@"^[\w~=|.,*-]+$", RegexOptions.CultureInvariant);

    /// <summary>The rule on a line of a filter list, or null for comments, element hiding rules
    /// and rules using options this engine doesn't support (those are skipped whole, never
    /// applied loosely).</summary>
    public static Filter? Parse(string line)
    {
        line = line.Trim();
        if (line.Length == 0 || line[0] is '!' or '[')
            return null;
        if (line.Contains("##") || line.Contains("#@#") || line.Contains("#?#") || line.Contains("#$#") ||
            line.Contains("#%#") || line.Contains("#@?#") || line.Contains("#@$#"))
            return null; // cosmetic

        var f = new Filter { Text = line };
        var rule = line;
        if (rule.StartsWith("@@", StringComparison.Ordinal))
        {
            f.Exception = true;
            rule = rule[2..];
        }

        var dollar = rule.LastIndexOf('$');
        if (dollar >= 0 && OptionsText.IsMatch(rule.AsSpan(dollar + 1)))
        {
            if (!f.ParseOptions(rule[(dollar + 1)..]))
                return null;
            rule = rule[..dollar];
        }
        if (f.HideException != 0 && !f.Exception)
            return null; // only meaningful as an exception
        if ((f.Types & RequestType.AnyRequest) == 0)
            return null; // popup / document only: nothing we filter

        if (rule.Length > 2 && rule[0] == '/' && rule[^1] == '/')
        {
            try
            {
                var options = RegexOptions.CultureInvariant | (f.MatchCase ? 0 : RegexOptions.IgnoreCase);
                f.Regex = new Regex(rule[1..^1], options, TimeSpan.FromMilliseconds(50));
            }
            catch (ArgumentException)
            {
                return null;
            }
            return f;
        }

        if (rule.StartsWith("||", StringComparison.Ordinal))
        {
            f.HostAnchor = true;
            rule = rule[2..];
        }
        else if (rule.StartsWith('|'))
        {
            f.StartAnchor = true;
            rule = rule[1..];
        }
        if (rule.EndsWith('|'))
        {
            f.EndAnchor = true;
            rule = rule[..^1];
        }
        if (!f.HostAnchor && !f.StartAnchor)
            rule = rule.TrimStart('*');
        if (rule.EndsWith('*'))
        {
            rule = rule.TrimEnd('*');
            f.EndAnchor = false;
        }
        f.Pattern = f.MatchCase ? rule : rule.ToLowerInvariant();
        return f;
    }

    bool ParseOptions(string options)
    {
        RequestType include = 0, exclude = 0;
        foreach (var option in options.Split(','))
        {
            var negated = option.StartsWith('~');
            var nameValue = negated ? option[1..] : option;
            var eq = nameValue.IndexOf('=');
            var name = eq >= 0 ? nameValue[..eq] : nameValue;
            var value = eq >= 0 ? nameValue[(eq + 1)..] : null;

            RequestType type = name switch
            {
                "script" => RequestType.Script,
                "image" => RequestType.Image,
                "stylesheet" or "css" => RequestType.Stylesheet,
                "xmlhttprequest" or "xhr" => RequestType.Xhr,
                "subdocument" or "frame" => RequestType.Subdocument,
                "media" => RequestType.Media,
                "font" => RequestType.Font,
                "object" => RequestType.Object,
                "websocket" => RequestType.WebSocket,
                "ping" => RequestType.Ping,
                "other" => RequestType.Other,
                "document" or "doc" => RequestType.Document,
                "popup" => RequestType.Popup,
                _ => 0,
            };
            if (type != 0)
            {
                if (negated)
                    exclude |= type;
                else
                    include |= type;
                continue;
            }

            switch (name)
            {
                case "third-party" or "3p":
                    ThirdParty = !negated;
                    break;
                case "first-party" or "1p":
                    ThirdParty = negated;
                    break;
                case "match-case":
                    MatchCase = true;
                    break;
                case "generichide" or "ghide":
                    HideException |= HidingException.Generic;
                    break;
                case "specifichide" or "shide":
                    HideException |= HidingException.Specific;
                    break;
                case "elemhide" or "ehide":
                    HideException |= HidingException.All;
                    break;
                case "important":
                    Important = true;
                    break;
                case "domain" or "from" when value is not null:
                    var domains = value.ToLowerInvariant().Split('|', StringSplitOptions.RemoveEmptyEntries);
                    Domains = NullIfEmpty(domains.Where(d => d[0] != '~'));
                    NotDomains = NullIfEmpty(domains.Where(d => d[0] == '~').Select(d => d[1..]));
                    break;
                default:
                    return false; // csp, rewrite, redirect, generichide...: not supported
            }
        }

        if (include != 0)
            Types = include;
        Types &= ~exclude;
        return true;
    }

    static string[]? NullIfEmpty(IEnumerable<string> items)
    {
        var array = items.ToArray();
        return array.Length > 0 ? array : null;
    }

    public bool Matches(in FilterRequest r)
    {
        if ((Types & r.Type) == 0)
            return false;
        if (ThirdParty is { } thirdParty && thirdParty != r.ThirdParty)
            return false;
        var page = r.PageHost;
        if (Domains is not null && (page is null || !Domains.Any(d => FilterRequest.IsSameOrSubdomain(page, d))))
            return false;
        if (NotDomains is not null && page is not null && NotDomains.Any(d => FilterRequest.IsSameOrSubdomain(page, d)))
            return false;

        if (Regex is not null)
        {
            try
            {
                return Regex.IsMatch(r.Url);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        var url = MatchCase ? r.Url : r.UrlLower;
        if (HostAnchor)
        {
            // At the start of the host or of any of its labels.
            for (var i = r.HostStart; i < r.HostEnd; i++)
            {
                if ((i == r.HostStart || url[i - 1] == '.') && MatchAt(url, i))
                    return true;
            }
            return false;
        }
        if (StartAnchor)
            return MatchAt(url, 0);

        var literal = LeadingLiteral();
        if (literal.Length == 0)
        {
            for (var i = 0; i <= url.Length; i++)
            {
                if (MatchAt(url, i))
                    return true;
            }
            return false;
        }
        for (var i = url.IndexOf(literal, StringComparison.Ordinal); i >= 0; i = url.IndexOf(literal, i + 1, StringComparison.Ordinal))
        {
            if (MatchAt(url, i))
                return true;
        }
        return false;
    }

    string LeadingLiteral()
    {
        var end = Pattern.AsSpan().IndexOfAny('*', '^');
        return end < 0 ? Pattern : Pattern[..end];
    }

    /// <summary>Matches the pattern (with * and ^) starting exactly at <paramref name="start"/>.</summary>
    bool MatchAt(string s, int start)
    {
        var p = Pattern;
        int si = start, pi = 0, starP = -1, starS = -1;
        while (true)
        {
            if (pi == p.Length)
            {
                if (!EndAnchor || si == s.Length)
                    return true;
            }
            else if (p[pi] == '*')
            {
                starP = pi++;
                starS = si;
                continue;
            }
            else if (si < s.Length && (p[pi] == '^' ? IsSeparator(s[si]) : p[pi] == s[si]))
            {
                pi++;
                si++;
                continue;
            }
            else if (p[pi] == '^' && si == s.Length)
            {
                pi++; // ^ also matches the end of the address
                continue;
            }

            if (starP < 0 || starS >= s.Length)
                return false;
            pi = starP + 1;
            si = ++starS;
        }
    }

    static bool IsSeparator(char c) =>
        c < 128 && !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.' or '%');

    /// <summary>
    /// A word of the pattern that every matching address must contain as a whole word (letters,
    /// digits, %), used to index the rule; null when there is none. Longest wins, common ones last.
    /// </summary>
    public string? Token()
    {
        if (Regex is not null)
            return null;
        string? best = null;
        var bestScore = 0;
        var p = Pattern.ToLowerInvariant();
        for (var i = 0; i < p.Length;)
        {
            if (!FilterRequest.IsTokenChar(p[i]))
            {
                i++;
                continue;
            }
            var j = i;
            while (j < p.Length && FilterRequest.IsTokenChar(p[j]))
                j++;
            var leftOk = i > 0 ? p[i - 1] != '*' : HostAnchor || StartAnchor;
            var rightOk = j < p.Length ? p[j] != '*' : EndAnchor;
            if (leftOk && rightOk)
            {
                var token = p[i..j];
                var score = token.Length + (CommonTokens.Contains(token) ? 0 : 100);
                if (score > bestScore)
                {
                    best = token;
                    bestScore = score;
                }
            }
            i = j;
        }
        return best;
    }

    static readonly HashSet<string> CommonTokens = new() { "http", "https", "www", "com", "net", "org", "js", "html", "php", "cdn", "static", "assets" };
}

/// <summary>A request in the form the filters check it.</summary>
readonly struct FilterRequest
{
    public readonly string Url, UrlLower;
    public readonly int HostStart, HostEnd;
    public readonly string Host;
    public readonly string? PageHost;
    public readonly bool ThirdParty;
    public readonly RequestType Type;

    public FilterRequest(string url, string? pageHost, RequestType type)
    {
        Url = url;
        UrlLower = url.ToLowerInvariant();
        Type = type;
        PageHost = pageHost?.ToLowerInvariant();

        var scheme = UrlLower.IndexOf("://", StringComparison.Ordinal);
        HostStart = scheme < 0 ? 0 : scheme + 3;
        var end = UrlLower.AsSpan(HostStart).IndexOfAny("/?#");
        HostEnd = end < 0 ? UrlLower.Length : HostStart + end;
        var at = UrlLower.LastIndexOf('@', HostEnd - 1, HostEnd - HostStart);
        if (at >= 0)
            HostStart = at + 1;
        var colon = UrlLower.IndexOf(':', HostStart, HostEnd - HostStart);
        if (colon >= 0 && UrlLower[HostStart] != '[')
            HostEnd = colon;
        Host = UrlLower[HostStart..HostEnd];

        ThirdParty = PageHost is null || BaseDomain(Host) != BaseDomain(PageHost);
    }

    public static bool IsTokenChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '%';

    public static bool IsSameOrSubdomain(string host, string domain) =>
        host.Length == domain.Length
            ? host == domain
            : host.Length > domain.Length && host.EndsWith(domain, StringComparison.Ordinal) && host[^(domain.Length + 1)] == '.';

    static readonly HashSet<string> SecondLevels = new() { "co", "com", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gob", "mil", "nic" };

    /// <summary>
    /// The registrable domain, roughly: the last two labels, or three under a country's
    /// second level like co.uk or com.au. (No public suffix list; good enough for "third-party".)
    /// </summary>
    public static string BaseDomain(string host)
    {
        if (host.Length == 0 || char.IsAsciiDigit(host[^1]) || host.Contains(':'))
            return host; // IP address
        var last = host.LastIndexOf('.');
        if (last <= 0)
            return host;
        var second = host.LastIndexOf('.', last - 1);
        if (second < 0)
            return host;
        var sld = host[(second + 1)..last];
        if (host.Length - last - 1 == 2 && SecondLevels.Contains(sld))
        {
            var third = host.LastIndexOf('.', second - 1);
            return third < 0 ? host : host[(third + 1)..];
        }
        return host[(second + 1)..];
    }
}

/// <summary>The parsed list: plain "||host^" rules in hash sets, the rest indexed by token.</summary>
sealed class FilterEngine
{
    readonly HashSet<string> blockedHosts = new();
    readonly HashSet<string> blockedThirdPartyHosts = new();
    readonly Dictionary<string, List<Filter>> blocks = new();
    readonly Dictionary<string, List<Filter>> exceptions = new();
    readonly List<Filter> untokenizedBlocks = new();
    readonly List<Filter> untokenizedExceptions = new();
    // Stand-in filters reported for hash-set hits.
    readonly Filter hostRule = new() { Text = "||host^" }, thirdPartyHostRule = new() { Text = "||host^$third-party" };

    public int Count { get; private set; }

    public readonly ElementHiding Hiding = new();
    readonly List<Filter> hideExceptions = new();
    string? lastHidingKey;
    (string Css, int Rules)? lastHiding;

    /// <summary>The element hiding stylesheet for a page (UI thread only), honouring the list's
    /// $generichide / $specifichide / $elemhide exceptions for it.</summary>
    public (string Css, int Rules)? HidingFor(string pageUrl, string host)
    {
        var page = new FilterRequest(pageUrl, host, RequestType.AnyRequest);
        HidingException off = 0;
        foreach (var f in hideExceptions)
        {
            if ((off & f.HideException) != f.HideException && f.Matches(page))
                off |= f.HideException;
        }
        if (off == HidingException.All)
            return null;

        var key = host + "|" + (int)off;
        if (key != lastHidingKey)
        {
            lastHiding = Hiding.Css(host, genericHide: off.HasFlag(HidingException.Generic), specificHide: off.HasFlag(HidingException.Specific));
            lastHidingKey = key;
        }
        return lastHiding;
    }

    public string Stats =>
        $"{Hiding.Count} hiding, {hideExceptions.Count} hiding exceptions, {blockedHosts.Count + blockedThirdPartyHosts.Count} hosts,{blocks.Count} block tokens, " +
        $"{untokenizedBlocks.Count} unindexed blocks, {exceptions.Count} exception tokens, {untokenizedExceptions.Count} unindexed exceptions";

    static readonly Regex PlainHost = new(@"^[a-z0-9.-]+\^$", RegexOptions.CultureInvariant);

    public static FilterEngine Parse(TextReader reader)
    {
        var engine = new FilterEngine();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] is '!' or '[' || engine.Hiding.TryAdd(line))
                continue;
            if (Filter.Parse(line) is { } filter)
                engine.Add(filter);
        }
        return engine;
    }

    void Add(Filter f)
    {
        Count++;
        if (f.HideException != 0)
        {
            hideExceptions.Add(f);
            return;
        }
        if (!f.Exception && !f.Important && f.HostAnchor && !f.EndAnchor && f.Regex is null &&
            f.Types == RequestType.AnyRequest && f.Domains is null && f.NotDomains is null && PlainHost.IsMatch(f.Pattern))
        {
            var host = f.Pattern[..^1];
            if (f.ThirdParty is null)
            {
                blockedHosts.Add(host);
                return;
            }
            if (f.ThirdParty == true)
            {
                blockedThirdPartyHosts.Add(host);
                return;
            }
        }

        var index = f.Exception ? exceptions : blocks;
        if (f.Token() is { } token)
        {
            if (!index.TryGetValue(token, out var list))
                index[token] = list = new List<Filter>(1);
            list.Add(f);
        }
        else
        {
            (f.Exception ? untokenizedExceptions : untokenizedBlocks).Add(f);
        }
    }

    /// <summary>The rule that blocks this request, or null when it may load.</summary>
    public Filter? Match(string url, string? pageHost, RequestType type)
    {
        var r = new FilterRequest(url, pageHost, type);
        var tokens = Tokens(r.UrlLower);

        Filter? block = null;
        for (var host = r.Host; host.Length > 0;)
        {
            if (blockedHosts.Contains(host))
            {
                block = hostRule;
                break;
            }
            if (r.ThirdParty && blockedThirdPartyHosts.Contains(host))
            {
                block = thirdPartyHostRule;
                break;
            }
            var dot = host.IndexOf('.');
            host = dot < 0 ? "" : host[(dot + 1)..];
        }
        block ??= Find(blocks, untokenizedBlocks, tokens, r, importantOnly: false);
        if (block is null)
            return null;
        if (block.Important)
            return block;
        // An @@ exception lets it through, unless an $important rule blocks it anyway.
        if (Find(exceptions, untokenizedExceptions, tokens, r, importantOnly: false) is null)
            return block;
        return Find(blocks, untokenizedBlocks, tokens, r, importantOnly: true);
    }

    static Filter? Find(Dictionary<string, List<Filter>> index, List<Filter> untokenized, HashSet<string> tokens, in FilterRequest r, bool importantOnly)
    {
        foreach (var token in tokens)
        {
            if (!index.TryGetValue(token, out var list))
                continue;
            foreach (var f in list)
            {
                if ((!importantOnly || f.Important) && f.Matches(r))
                    return f;
            }
        }
        foreach (var f in untokenized)
        {
            if ((!importantOnly || f.Important) && f.Matches(r))
                return f;
        }
        return null;
    }

    static HashSet<string> Tokens(string url)
    {
        var tokens = new HashSet<string>();
        for (var i = 0; i < url.Length;)
        {
            if (!FilterRequest.IsTokenChar(url[i]))
            {
                i++;
                continue;
            }
            var j = i;
            while (j < url.Length && FilterRequest.IsTokenChar(url[j]))
                j++;
            tokens.Add(url[i..j]);
            i = j;
        }
        return tokens;
    }
}
