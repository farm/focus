using Android.Content;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Android.Widget;

namespace Tabnesia;

// Long-press menu for links, images, email addresses and phone numbers in a page.
public partial class MainActivity
{
    public override void OnCreateContextMenu(IContextMenu? menu, View? v, IContextMenuContextMenuInfo? menuInfo)
    {
        base.OnCreateContextMenu(menu, v, menuInfo);
        if (menu is null || v is not WebView web || Current?.View != web)
            return;

        var hit = web.GetHitTestResult();
        var extra = hit?.Extra;
        if (hit is null || string.IsNullOrEmpty(extra))
            return;

        switch (hit.Type)
        {
            case HitTestResult.SrcAnchorType:
                menu.SetHeaderTitle(extra);
                AddLinkItems(menu, extra);
                break;

            case HitTestResult.SrcImageAnchorType:
                // An image inside a link: Extra is the image URL; the link's own URL has to
                // be asked for separately, so resolve it when an item is picked.
                menu.SetHeaderTitle(extra);
                AddLinkItems(menu, null, web, extra);
                AddImageItems(menu, extra);
                break;

            case HitTestResult.ImageType:
                menu.SetHeaderTitle(extra);
                AddImageItems(menu, extra);
                break;

            case HitTestResult.EmailType:
                menu.SetHeaderTitle(extra);
                Add(menu, Resource.String.send_email, () => OpenExternalUri("mailto:" + extra));
                Add(menu, Resource.String.copy_email, () => CopyToClipboard(extra, Resource.String.copied));
                break;

            case HitTestResult.PhoneType:
                menu.SetHeaderTitle(extra);
                Add(menu, Resource.String.call, () => OpenExternalUri("tel:" + extra));
                Add(menu, Resource.String.copy_phone, () => CopyToClipboard(extra, Resource.String.copied));
                break;
        }
    }

    /// <summary>
    /// Link items. Pass <paramref name="url"/> when the link URL is known, or the WebView and a
    /// fallback (image) URL to resolve the link's href at click time.
    /// </summary>
    void AddLinkItems(IContextMenu menu, string? url, WebView? web = null, string? fallback = null)
    {
        void WithUrl(Action<string> action)
        {
            if (url is not null)
                action(url);
            else
                ResolveLinkUrl(web!, fallback!, action);
        }

        Add(menu, Resource.String.open_in_new_tab, () => WithUrl(u => OpenInNewTab(u, background: true)));
        Add(menu, Resource.String.open_in_new_tab_switch, () => WithUrl(u => OpenInNewTab(u, background: false)));
        Add(menu, Resource.String.copy_link, () => WithUrl(u => CopyToClipboard(u, Resource.String.link_copied)));
        Add(menu, Resource.String.share_link, () => WithUrl(Share));
    }

    void AddImageItems(IContextMenu menu, string imageUrl)
    {
        Add(menu, Resource.String.open_image_in_new_tab, () => OpenInNewTab(imageUrl, background: true));
        Add(menu, Resource.String.copy_image_address, () => CopyToClipboard(imageUrl, Resource.String.link_copied));
        Add(menu, Resource.String.share_image, () => Share(imageUrl));
    }

    static void Add(IContextMenu menu, int title, Action action) =>
        menu.Add(title)!.SetOnMenuItemClickListener(new MenuItemClickListener(action));

    /// <summary>Asks WebView for the href of the long-pressed link (delivered asynchronously).</summary>
    static void ResolveLinkUrl(WebView web, string fallback, Action<string> action)
    {
        var handler = new Handler(Looper.MainLooper!, new HandlerCallback(msg =>
        {
            var href = msg.Data?.GetString("url");
            action(string.IsNullOrEmpty(href) ? fallback : href);
        }));
        web.RequestFocusNodeHref(handler.ObtainMessage());
    }

    void OpenInNewTab(string url, bool background)
    {
        var scheme = Android.Net.Uri.Parse(url)?.Scheme?.ToLowerInvariant();
        if (scheme is not ("http" or "https" or "data" or "about"))
        {
            OpenExternalUri(url); // mailto:, tel:, app links...
            return;
        }
        OpenTab(url, focusAddress: false, opener: Current, background: background);
        if (background)
            Toast.MakeText(this, Resource.String.opened_in_new_tab, ToastLength.Short)!.Show();
    }

    void OpenExternalUri(string uri)
    {
        if (Current is { } tab)
            ((ITabHost)this).OpenExternal(tab, uri);
    }

    void CopyToClipboard(string text, int toast)
    {
        var clipboard = (ClipboardManager?)GetSystemService(ClipboardService);
        clipboard?.PrimaryClip = ClipData.NewPlainText(text, text);
        // Android 13+ shows its own "copied" confirmation.
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            Toast.MakeText(this, toast, ToastLength.Short)!.Show();
    }

    void Share(string text)
    {
        var send = new Intent(Intent.ActionSend);
        send.SetType("text/plain");
        send.PutExtra(Intent.ExtraText, text);
        StartActivity(Intent.CreateChooser(send, (string?)null));
    }
}

sealed class MenuItemClickListener : Java.Lang.Object, IMenuItemOnMenuItemClickListener
{
    readonly Action action;
    public MenuItemClickListener(Action action) => this.action = action;
    public bool OnMenuItemClick(IMenuItem item)
    {
        action();
        return true;
    }
}

sealed class HandlerCallback : Java.Lang.Object, Handler.ICallback
{
    readonly Action<Message> action;
    public HandlerCallback(Action<Message> action) => this.action = action;
    public bool HandleMessage(Message msg)
    {
        action(msg);
        return true;
    }
}
