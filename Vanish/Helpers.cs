using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace Vanish;

/// <summary>Detects a horizontal fling. Reports +1 for "next" (finger moves right-to-left) and -1 for "previous".</summary>
sealed class SwipeListener : GestureDetector.SimpleOnGestureListener
{
    readonly Action<int> onSwipe;
    readonly float minDistance;
    readonly float minVelocity;

    public SwipeListener(Context context, Action<int> onSwipe)
    {
        this.onSwipe = onSwipe;
        var density = context.Resources!.DisplayMetrics!.Density;
        minDistance = 48 * density;
        minVelocity = 300 * density;
    }

    public override bool OnDown(MotionEvent e) => true;

    public override bool OnFling(MotionEvent? e1, MotionEvent e2, float velocityX, float velocityY)
    {
        if (e1 is null)
            return false;
        var dx = e2.GetX() - e1.GetX();
        var dy = e2.GetY() - e1.GetY();
        if (Math.Abs(dx) < minDistance || Math.Abs(dx) < Math.Abs(dy) * 1.5f || Math.Abs(velocityX) < minVelocity)
            return false;
        onSwipe(dx < 0 ? 1 : -1);
        return true;
    }
}

/// <summary>Rows of the full-screen tab list: favicon, title over address, close button.</summary>
sealed class TabListAdapter : BaseAdapter<BrowserTab>
{
    readonly Context context;
    readonly IReadOnlyList<BrowserTab> tabs;
    readonly Func<int> currentIndex;
    readonly Action<BrowserTab> onClose;
    readonly Action<BrowserTab> onTogglePin;

    public TabListAdapter(Context context, IReadOnlyList<BrowserTab> tabs, Func<int> currentIndex,
        Action<BrowserTab> onClose, Action<BrowserTab> onTogglePin)
    {
        this.context = context;
        this.tabs = tabs;
        this.currentIndex = currentIndex;
        this.onClose = onClose;
        this.onTogglePin = onTogglePin;
    }

    public override BrowserTab this[int position] => tabs[position];
    public override int Count => tabs.Count;
    public override long GetItemId(int position) => position;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var view = convertView ?? LayoutInflater.From(context)!.Inflate(Resource.Layout.tab_item, parent, false)!;
        var tab = tabs[position];

        var icon = view.FindViewById<ImageView>(Resource.Id.tab_icon)!;
        var title = view.FindViewById<TextView>(Resource.Id.tab_title)!;
        var url = view.FindViewById<TextView>(Resource.Id.tab_url)!;
        var pin = view.FindViewById<ImageButton>(Resource.Id.tab_pin)!;
        var close = view.FindViewById<ImageButton>(Resource.Id.tab_close)!;

        // Colours are read on every bind so rows follow a live light/dark switch.
        var foreground = new Color(context.GetColor(Resource.Color.chrome_foreground));
        var secondary = new Color(context.GetColor(Resource.Color.chrome_hint));
        var isCurrent = position == currentIndex();

        if (tab.Favicon is { } favicon)
        {
            icon.ImageTintList = null;
            icon.SetImageBitmap(favicon);
        }
        else
        {
            icon.SetImageResource(Resource.Drawable.ic_globe);
            icon.ImageTintList = ColorStateList.ValueOf(secondary);
        }

        title.Text = DisplayTitle(tab);
        title.SetTextColor(foreground);
        title.SetTypeface(null, isCurrent ? TypefaceStyle.Bold : TypefaceStyle.Normal);
        url.Text = tab.Url;
        url.SetTextColor(secondary);
        url.Visibility = tab.Url.Length > 0 ? ViewStates.Visible : ViewStates.Gone;

        // Blank tabs have nothing to keep; leave the space so rows stay aligned.
        pin.Visibility = tab.Url.Length > 0 ? ViewStates.Visible : ViewStates.Invisible;
        pin.SetImageResource(tab.Pinned ? Resource.Drawable.ic_pin_filled : Resource.Drawable.ic_pin);
        pin.ImageTintList = ColorStateList.ValueOf(tab.Pinned ? new Color(context.GetColor(Resource.Color.accent)) : secondary);
        pin.ContentDescription = context.GetString(tab.Pinned ? Resource.String.unpin_tab : Resource.String.pin_tab);
        pin.SetOnClickListener(new ClickListener(() => onTogglePin(tab)));

        close.ImageTintList = ColorStateList.ValueOf(secondary);
        close.ContentDescription = context.GetString(Resource.String.close_tab, new Java.Lang.String(title.Text ?? ""));
        close.SetOnClickListener(new ClickListener(() => onClose(tab)));

        // Setting a background adopts the drawable's padding; keep the row's own.
        int pl = view.PaddingLeft, pt = view.PaddingTop, pr = view.PaddingRight, pb = view.PaddingBottom;
        view.Background = RowBackground(isCurrent, tab.Pinned);
        view.SetPadding(pl, pt, pr, pb);
        return view;
    }

    /// <summary>
    /// Rounded cards: the tab you came from gets the address-bar colour, kept tabs an
    /// accent tint (mixed into the address-bar colour when it is both).
    /// </summary>
    Drawable? RowBackground(bool isCurrent, bool pinned)
    {
        if (!isCurrent && !pinned)
            return null;

        var density = context.Resources!.DisplayMetrics!.Density;
        var fill = isCurrent ? new Color(context.GetColor(Resource.Color.address_background)) : Color.Transparent;
        if (pinned)
            fill = Blend(fill, context.GetColor(Resource.Color.accent), isCurrent ? 0.22f : 0.14f);

        var card = new GradientDrawable();
        card.SetCornerRadius(16 * density);
        card.SetColor(fill);
        int h = (int)(8 * density), v = (int)(2 * density);
        return new InsetDrawable(card, h, v, h, v);
    }

    /// <summary>Mixes <paramref name="amount"/> of the accent into a colour, or a translucent accent over a transparent one.</summary>
    static Color Blend(Color baseColor, int accent, float amount)
    {
        var a = new Color(accent);
        if (baseColor.A == 0)
            return Color.Argb((int)(255 * amount), a.R, a.G, a.B);
        int Mix(int b, int c) => (int)(b + (c - b) * amount);
        return Color.Rgb(Mix(baseColor.R, a.R), Mix(baseColor.G, a.G), Mix(baseColor.B, a.B));
    }

    /// <summary>Page title, else the site's host, else "New tab" for a blank tab.</summary>
    string DisplayTitle(BrowserTab tab)
    {
        var pageTitle = tab.PageTitle;
        if (pageTitle.Length > 0)
            return pageTitle;
        var host = tab.Url.Length > 0 ? Android.Net.Uri.Parse(tab.Url)?.Host : null;
        return !string.IsNullOrEmpty(host) ? host : context.GetString(Resource.String.new_tab);
    }
}

sealed class ClickListener : Java.Lang.Object, View.IOnClickListener
{
    readonly Action action;
    public ClickListener(Action action) => this.action = action;
    public void OnClick(View? v) => action();
}

sealed class BackCallback : Java.Lang.Object, Android.Window.IOnBackInvokedCallback
{
    readonly Action action;
    public BackCallback(Action action) => this.action = action;
    public void OnBackInvoked() => action();
}

sealed class InsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
{
    readonly Func<View, WindowInsets, WindowInsets> apply;
    public InsetsListener(Func<View, WindowInsets, WindowInsets> apply) => this.apply = apply;
    public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets) => apply(v, insets);
}
