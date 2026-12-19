using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Webkit;

namespace Tabnesia;

/// <summary>What a tab needs from the activity hosting it.</summary>
interface ITabHost
{
    void OnTabChanged(BrowserTab tab);
    void OnNewWindowRequested(BrowserTab opener, Android.OS.Message resultMsg);
    void OnCloseWindowRequested(BrowserTab tab);
    void OnRendererGone(BrowserTab tab);
    void OpenExternal(BrowserTab tab, string url);
    void ShowFullscreen(View view, WebChromeClient.ICustomViewCallback callback);
    void HideFullscreen();
    bool ShowFileChooser(IValueCallback callback, WebChromeClient.FileChooserParams parameters);
    float PullsStartBelow { get; }
    void OnPull(BrowserTab tab, float distance);
    void OnPullReleased(BrowserTab tab, float distance);
}

/// <summary>One browser tab: a WebView plus the bits of state the UI shows.</summary>
sealed class BrowserTab : ITab
{
    string url = "";

    public BrowserTab(Context context, ITabHost host)
    {
        var view = new TabWebView(context);
        view.PullsStartBelow = () => host.PullsStartBelow;
        view.Pulled = distance => host.OnPull(this, distance);
        view.Released = distance => host.OnPullReleased(this, distance);
        View = view;
        View.LayoutParameters = new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);

        var s = View.Settings;
        s.JavaScriptEnabled = true;
        s.DomStorageEnabled = true;
        s.SetSupportMultipleWindows(true);          // target=_blank / window.open -> new tab
        s.JavaScriptCanOpenWindowsAutomatically = false; // no popups without a user gesture
        s.SetGeolocationEnabled(false);
        s.AllowFileAccess = false;
        s.AllowContentAccess = false;
        s.BuiltInZoomControls = true;
        s.DisplayZoomControls = false;
        s.LoadWithOverviewMode = true;
        s.UseWideViewPort = true;
        s.MediaPlaybackRequiresUserGesture = true;

        CookieManager.Instance?.SetAcceptThirdPartyCookies(View, false);

        View.SetWebViewClient(new TabWebViewClient(this, host));
        View.SetWebChromeClient(new TabChromeClient(this, host));
    }

    public WebView View { get; }

    /// <summary>
    /// True once a page has been shown. Until then the tab has the theme's page colour, so a new
    /// tab doesn't flash white in dark theme; after, white, the colour every browser gives a page
    /// that sets no background of its own. In dark theme some sites (BBC) set only their text
    /// colour, which was unreadable on the dark colour. Sites with a dark theme paint over it.
    /// </summary>
    public bool ShowsPage { get; private set; }

    /// <summary>The colour behind this tab's page: see <see cref="ShowsPage"/>.</summary>
    public void PaintBackground(Color themePage) => View.SetBackgroundColor(ShowsPage ? Color.White : themePage);

    internal void PageShown()
    {
        if (ShowsPage)
            return;
        ShowsPage = true;
        View.SetBackgroundColor(Color.White);
    }

    /// <summary>The tab that opened this one via a link/window.open, if any.</summary>
    public BrowserTab? Opener { get; set; }
    ITab? ITab.Opener => Opener;

    public int Progress { get; internal set; } = 100;

    /// <summary>The page's favicon, once WebView has delivered it (for a kept tab not loaded yet, the one saved last session).</summary>
    public Bitmap? Favicon { get; internal set; }

    /// <summary>What the page looked like when last left (half size, in memory only), for the address bar swipe.</summary>
    public Bitmap? Snapshot { get; set; }

    /// <summary>Current URL, or empty for a blank tab.</summary>
    public string Url => url;

    /// <summary>A blank tab nothing has been loaded in yet.</summary>
    public bool IsUnused => url.Length == 0 && !View.CanGoBack();

    /// <summary>Marked by the user to be reopened on the next launch.</summary>
    public bool Pinned { get; set; }

    /// <summary>The page's own title, or the saved one for a restored tab not loaded yet, or "".</summary>
    public string PageTitle
    {
        get
        {
            var title = View.Title;
            if (PageLabel.IsTitle(title, url) && title != "about:blank")
                return title!;
            return savedTitle;
        }
    }

    public bool IsDestroyed { get; private set; }

    string? pendingUrl;
    string savedTitle = "";
    string? savedHistory;   // from last session, until this tab loads
    int historyVersion;     // bumped when the back/forward list, a title or an icon may have changed
    (int Version, string? History, IReadOnlyDictionary<string, string>? Icons) historyCache = (-1, null, null);

    // Favicons saved with this kept tab last session (page URL → base64 PNG). A restored
    // history has no icons of its own until each page is visited again, so these fill in.
    IReadOnlyDictionary<string, string>? savedIcons;
    readonly Dictionary<string, Bitmap?> decodedIcons = new();

    internal void SetUrl(string? value)
    {
        url = value is null or "about:blank" ? "" : value;
        if (url.Length > 0)
            PageHost = Android.Net.Uri.Parse(url)?.Host;
    }

    /// <summary>
    /// The host of the page shown (or being loaded), for the ad blocker on network threads:
    /// set as soon as the page's own request goes out, ahead of the page's subresources.
    /// </summary>
    public volatile string? PageHost;

    internal void HistoryChanged() => historyVersion++;

    /// <summary>
    /// A tab brought back from the last session: shows its address and title but loads only
    /// when first shown, then with its back/forward history from last time.
    /// </summary>
    public void Restore(KeptEntry entry)
    {
        SetUrl(entry.Url);
        pendingUrl = entry.Url;
        savedTitle = entry.Title;
        savedHistory = entry.History;
        savedIcons = entry.Icons;
        Favicon = SavedIcon(entry.Url);
    }

    /// <summary>A history entry's favicon: the live one, else the one saved with this kept tab.</summary>
    public Bitmap? IconFor(WebHistoryItem item) => item.Favicon ?? SavedIcon(item.Url);

    Bitmap? SavedIcon(string? page)
    {
        if (page is null || savedIcons is null || !savedIcons.TryGetValue(page, out var data))
            return null;
        if (!decodedIcons.TryGetValue(page, out var bitmap))
            decodedIcons[page] = bitmap = FaviconData.Decode(data);
        return bitmap;
    }

    /// <summary>Favicons of the pages in this tab's back/forward list, for saving with it.</summary>
    IReadOnlyDictionary<string, string>? CaptureIcons()
    {
        var list = View.CopyBackForwardList();
        var icons = new Dictionary<string, string>();
        for (var i = 0; i < list.Size; i++)
        {
            if (list.GetItemAtIndex(i) is not { Url: { } page } item || icons.ContainsKey(page))
                continue;
            var live = item.Favicon ?? (i == list.CurrentIndex ? Favicon : null);
            var data = live is not null ? FaviconData.Encode(live) : null;
            if (data is null)
                savedIcons?.TryGetValue(page, out data);
            if (data is not null)
                icons[page] = data;
        }
        return icons.Count > 0 ? icons : null;
    }

    public void EnsureLoaded()
    {
        if (pendingUrl is not { } pending)
            return;
        pendingUrl = null;
        var history = savedHistory;
        savedHistory = null;
        if (history is null || !TabHistory.Restore(View, history))
            Load(pending); // no usable history: just the page itself
    }

    /// <summary>This tab as a kept entry, with its current history (or last session's, if not loaded yet).</summary>
    public KeptEntry ToKeptEntry()
    {
        if (pendingUrl is not null)
            return new KeptEntry(url, PageTitle, savedHistory, savedIcons);
        if (historyCache.Version != historyVersion)
            historyCache = (historyVersion, TabHistory.Capture(View), CaptureIcons());
        return new KeptEntry(url, PageTitle, historyCache.History, historyCache.Icons);
    }

    public void Load(string address)
    {
        SetUrl(address);
        View.LoadUrl(address);
    }

    public void Destroy()
    {
        if (IsDestroyed) return;
        IsDestroyed = true;
        (View.Parent as ViewGroup)?.RemoveView(View);
        View.StopLoading();
        View.ClearHistory();
        View.Destroy();
    }
}

sealed class TabWebViewClient : WebViewClient
{
    readonly BrowserTab tab;
    readonly ITabHost host;

    public TabWebViewClient(BrowserTab tab, ITabHost host)
    {
        this.tab = tab;
        this.host = host;
    }

    public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
    {
        var uri = request?.Url;
        if (uri is null || UrlPolicy.StaysInTab(uri.Scheme))
            return false;

        // mailto:, tel:, intent:, market:, app deep links... hand off to other apps,
        // but only when the user actually triggered it (or it's a redirect from a tap).
        if (request!.HasGesture || request.IsRedirect)
            host.OpenExternal(tab, uri.ToString()!);
        return true;
    }

    public override WebResourceResponse? ShouldInterceptRequest(WebView? view, IWebResourceRequest? request)
    {
        if (request is null)
            return null;
        if (request.IsForMainFrame)
        {
            // Pages themselves always load; note which one so its requests are judged by it.
            tab.PageHost = request.Url?.Host;
            return null;
        }
        return AdBlocker.Intercept(request, tab.PageHost);
    }

    public override void OnPageStarted(WebView? view, string? url, Bitmap? favicon)
    {
        // New page: drop the old site's icon (favicon is usually null here; the real one
        // arrives later via OnReceivedIcon).
        if (Android.Net.Uri.Parse(url ?? "")?.Host != Android.Net.Uri.Parse(tab.Url)?.Host)
            tab.Favicon = favicon;
        else if (favicon is not null)
            tab.Favicon = favicon;
        tab.SetUrl(url);
        host.OnTabChanged(tab);
        if (view is not null)
            AdBlocker.HideElements(view, url); // as early as possible; often too early, hence the two below
    }

    public override void OnPageCommitVisible(WebView? view, string? url)
    {
        if (url is not null && !url.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
            tab.PageShown();
        if (view is not null)
            AdBlocker.HideElements(view, url); // the new document exists, before it is first drawn
    }

    public override void OnPageFinished(WebView? view, string? url)
    {
        if (view is not null)
        {
            AdBlocker.HideElements(view, url);
            AdBlocker.CountHidden(view, url);
        }
        tab.SetUrl(url);
        tab.HistoryChanged(); // title and scroll state settle here
        host.OnTabChanged(tab);
    }

    public override void DoUpdateVisitedHistory(WebView? view, string? url, bool isReload)
    {
        tab.SetUrl(url);
        tab.HistoryChanged();
        host.OnTabChanged(tab);
    }

    public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
    {
        // Returning true keeps the app alive; the host replaces the dead WebView.
        host.OnRendererGone(tab);
        return true;
    }
}

sealed class TabChromeClient : WebChromeClient
{
    readonly BrowserTab tab;
    readonly ITabHost host;

    public TabChromeClient(BrowserTab tab, ITabHost host)
    {
        this.tab = tab;
        this.host = host;
    }

    public override void OnProgressChanged(WebView? view, int newProgress)
    {
        tab.Progress = newProgress;
        host.OnTabChanged(tab);
    }

    public override void OnReceivedTitle(WebView? view, string? title)
    {
        tab.HistoryChanged();
        host.OnTabChanged(tab);
    }

    public override void OnReceivedIcon(WebView? view, Bitmap? icon)
    {
        tab.Favicon = icon;
        tab.HistoryChanged(); // a kept tab saves its pages' icons
        host.OnTabChanged(tab);
    }

    public override bool OnCreateWindow(WebView? view, bool isDialog, bool isUserGesture, Android.OS.Message? resultMsg)
    {
        if (!isUserGesture || resultMsg is null)
            return false;
        host.OnNewWindowRequested(tab, resultMsg);
        return true;
    }

    public override void OnCloseWindow(WebView? window) => host.OnCloseWindowRequested(tab);

    public override void OnShowCustomView(View? view, ICustomViewCallback? callback)
    {
        if (view is not null && callback is not null)
            host.ShowFullscreen(view, callback);
    }

    public override void OnHideCustomView() => host.HideFullscreen();

    public override bool OnShowFileChooser(WebView? webView, IValueCallback? filePathCallback, FileChooserParams? fileChooserParams) =>
        filePathCallback is not null && fileChooserParams is not null &&
        host.ShowFileChooser(filePathCallback, fileChooserParams);

    // Never grant location, camera or microphone.
    public override void OnGeolocationPermissionsShowPrompt(string? origin, GeolocationPermissions.ICallback? callback) =>
        callback?.Invoke(origin, false, false);

    public override void OnPermissionRequest(PermissionRequest? request) => request?.Deny();
}
