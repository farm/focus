using System.Diagnostics;
using Android.Content;
using Android.Webkit;

namespace Tabnesia;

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
        var files = context.FilesDir!.AbsolutePath;
        Stream Open(string asset) => context.Assets!.Open(asset);
        Ads.Init(Open, files, AppSettings.AdBlockEnabled);
        Trackers.Init(Open, files, AppSettings.PrivacyBlockEnabled);
        Cookies.Init(Open, files, AppSettings.CookieBlockEnabled);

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

        var type = RequestTypes.Guess(url, request.Url?.Path, request.RequestHeaders);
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
            HideElements(view, list, url, host);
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
            CountHidden(view, list);
        view.PostDelayed(() =>
        {
            if (view.Url == url)
                foreach (var list in Lists)
                    CountHidden(view, list);
        }, 5000);
    }

    static void HideElements(WebView view, FilterList list, string url, string host)
    {
        if (list.HidingScript(url, host) is not var (script, rules))
            return;
        view.EvaluateJavascript(script, null);
#if DEBUG
        // Every rule should survive parsing; fewer means a group had a selector WebView rejects.
        // Then how many elements the rules hide right now.
        var check = $"(function(){{var s=document.getElementById('{list.StyleId}');if(!s||!s.sheet)return'none';var r=s.sheet.cssRules,n=0;" +
            "for(var i=0;i<r.length;i++)n+=document.querySelectorAll(r[i].selectorText).length;return r.length+' parsed, '+n+' elements hidden'})()";
        view.EvaluateJavascript(check, new JsResult(result =>
            Android.Util.Log.Debug(Tag, $"{list.Name} hiding on {host}: {rules} rules ({script.Length} chars): {result}")));
#endif
    }

    static void CountHidden(WebView view, FilterList list)
    {
        if (!list.Enabled)
            return;
#if DEBUG
        var watch = Stopwatch.StartNew();
#endif
        view.EvaluateJavascript(list.CountScript, new JsResult(result =>
        {
            if (int.TryParse(result, out var n) && n > 0)
                list.Hit(n);
#if DEBUG
            Android.Util.Log.Debug(Tag, $"{list.Name} counted {result} newly hidden in {watch.ElapsedMilliseconds} ms, {list.Hits} hits so far");
#endif
        }));
    }

    /// <summary>Keeps each list's hit count in settings. UI thread.</summary>
    public static void SaveHits()
    {
        foreach (var list in Lists)
            list.SaveHits();
    }

    internal sealed class JsResult(Action<string?> action) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => action(value?.ToString());
    }

    sealed class BlockingServiceWorkerClient : ServiceWorkerClient
    {
        public override WebResourceResponse? ShouldInterceptRequest(IWebResourceRequest? request) => Intercept(request, null);
    }
}
