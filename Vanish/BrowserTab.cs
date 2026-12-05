using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Webkit;

namespace Vanish;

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
}

/// <summary>One browser tab: a WebView plus the bits of state the UI shows.</summary>
sealed class BrowserTab
{
    string url = "";

    public BrowserTab(Context context, ITabHost host)
    {
        View = new WebView(context);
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

    /// <summary>The tab that opened this one via a link/window.open, if any.</summary>
    public BrowserTab? Opener { get; set; }

    public int Progress { get; internal set; } = 100;

    /// <summary>The page's favicon, once WebView has delivered it (kept in memory only).</summary>
    public Bitmap? Favicon { get; internal set; }

    /// <summary>Current URL, or empty for a blank tab.</summary>
    public string Url => url;

    /// <summary>Marked by the user to be reopened on the next launch.</summary>
    public bool Pinned { get; set; }

    /// <summary>The page's own title, or the saved one for a restored tab not loaded yet, or "".</summary>
    public string PageTitle
    {
        get
        {
            var title = View.Title;
            if (!string.IsNullOrWhiteSpace(title) && title != "about:blank" && title != url)
                return title;
            return savedTitle;
        }
    }

    public bool IsDestroyed { get; private set; }

    string? pendingUrl;
    string savedTitle = "";

    internal void SetUrl(string? value) =>
        url = value is null or "about:blank" ? "" : value;

    /// <summary>A tab brought back from the last session: shows its address and title but loads only when first shown.</summary>
    public void Restore(string address, string title)
    {
        SetUrl(address);
        pendingUrl = address;
        savedTitle = title;
    }

    public void EnsureLoaded()
    {
        if (pendingUrl is { } pending)
        {
            pendingUrl = null;
            Load(pending);
        }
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
        var scheme = uri?.Scheme?.ToLowerInvariant();
        if (uri is null || scheme is null or "http" or "https" or "about" or "data" or "blob" or "javascript")
            return false;

        // mailto:, tel:, intent:, market:, app deep links... hand off to other apps,
        // but only when the user actually triggered it (or it's a redirect from a tap).
        if (request!.HasGesture || request.IsRedirect)
            host.OpenExternal(tab, uri.ToString()!);
        return true;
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
    }

    public override void OnPageFinished(WebView? view, string? url)
    {
        tab.SetUrl(url);
        host.OnTabChanged(tab);
    }

    public override void DoUpdateVisitedHistory(WebView? view, string? url, bool isReload)
    {
        tab.SetUrl(url);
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

    public override void OnReceivedTitle(WebView? view, string? title) => host.OnTabChanged(tab);

    public override void OnReceivedIcon(WebView? view, Bitmap? icon)
    {
        tab.Favicon = icon;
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
