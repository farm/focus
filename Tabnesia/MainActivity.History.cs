using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Webkit;
using Android.Widget;

namespace Tabnesia;

// The "..." menu next to the tab button, and the History page it opens: the current tab's
// back/forward list, newest first. Tapping an entry jumps there within the tab's history.
public partial class MainActivity
{
    ImageButton menuButton = null!;
    View historyScreen = null!;
    TextView historyTitle = null!;
    ListView historyList = null!;
    TextView historyEmpty = null!;
    HistoryAdapter historyAdapter = null!;

    bool HistoryVisible => historyScreen.Visibility == ViewStates.Visible;

    void SetUpHistory()
    {
        menuButton = FindViewById<ImageButton>(Resource.Id.menu_button)!;
        historyScreen = FindViewById(Resource.Id.history_screen)!;
        historyTitle = FindViewById<TextView>(Resource.Id.history_title)!;
        historyList = FindViewById<ListView>(Resource.Id.history_list)!;
        historyEmpty = FindViewById<TextView>(Resource.Id.history_empty)!;

        historyAdapter = new HistoryAdapter(this);
        historyList.Adapter = historyAdapter;
        historyList.ItemClick += (_, e) =>
        {
            var steps = historyAdapter.StepsTo(e.Position);
            var tab = Current;
            HideHistory();
            if (steps != 0 && tab is not null && tab.View.CanGoBackOrForward(steps))
                tab.View.GoBackOrForward(steps);
        };

        menuButton.Click += (_, _) => ShowMenu();
    }

    const int MaxMenuTitle = 60;

    /// <summary>
    /// The "..." menu: a full-width sheet just above the bottom bar with Back and Forward
    /// (each naming, and showing the icon of, the page it leads to) and History.
    /// </summary>
    void ShowMenu()
    {
        address.ClearFocus();
        var tab = Current;
        tab?.EnsureLoaded();
        var list = tab?.View.CopyBackForwardList();
        var index = list?.CurrentIndex ?? -1;
        var density = Resources!.DisplayMetrics!.Density;

        var sheet = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
        var pad = (int)(8 * density);
        sheet.SetPadding(0, pad, 0, pad);
        var card = new GradientDrawable();
        card.SetColor(GetColor(Resource.Color.address_background));
        var r = 20 * density;
        card.SetCornerRadii(new[] { r, r, r, r, 0f, 0f, 0f, 0f }); // rounded top, flush with the bar
        sheet.Background = card;

        var popup = new PopupWindow(sheet, ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, true)
        {
            Elevation = 8 * density,
            OutsideTouchable = true,
        };
        popup.SetBackgroundDrawable(new ColorDrawable(Color.Transparent)); // lets outside taps and Back dismiss it

        void Run(Action action)
        {
            popup.Dismiss();
            action();
        }

        sheet.AddView(NavRow(Resource.Drawable.ic_arrow_back, Resource.String.back, tab, list, index - 1,
            tab?.View.CanGoBack() == true, () => Run(() => tab!.View.GoBack())));
        sheet.AddView(NavRow(Resource.Drawable.ic_arrow_forward, Resource.String.forward, tab, list, index + 1,
            tab?.View.CanGoForward() == true, () => Run(() => tab!.View.GoForward())));
        sheet.AddView(MenuRow(Resource.Drawable.ic_history, null, GetString(Resource.String.history), true,
            () => Run(ShowHistory)));
        sheet.AddView(MenuRow(Resource.Drawable.ic_settings, null, GetString(Resource.String.settings), true,
            () => Run(ShowSettings)));

        // Sit directly on top of the bottom bar, across the whole window.
        int Top()
        {
            var at = new int[2];
            bottomBar.GetLocationInWindow(at);
            sheet.Measure(View.MeasureSpec.MakeMeasureSpec(root.Width, MeasureSpecMode.Exactly),
                View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
            return at[1] - sheet.MeasuredHeight;
        }
        popup.ShowAtLocation(root, GravityFlags.Top | GravityFlags.Left, 0, Top());
        SetMenuUp(true);

        // The bar moves after the menu opens when the keyboard was up (opening the menu
        // closes it) or the window resizes: follow it.
        void Follow(object? sender, View.LayoutChangeEventArgs e)
        {
            if (popup.IsShowing)
                popup.Update(0, Top(), -1, -1);
        }
        bottomBar.LayoutChange += Follow;
        popup.DismissEvent += (_, _) =>
        {
            bottomBar.LayoutChange -= Follow;
            SetMenuUp(false);
        };
    }

    /// <summary>A Back or Forward row naming the page it leads to, disabled when there is none.</summary>
    View NavRow(int arrow, int fallback, BrowserTab? tab, WebBackForwardList? list, int target, bool enabled, Action onClick)
    {
        var label = GetString(fallback);
        Bitmap? favicon = null;
        if (enabled && list?.GetItemAtIndex(target) is { } item)
        {
            var url = item.Url ?? "";
            var title = !string.IsNullOrWhiteSpace(item.Title) && item.Title != url
                ? item.Title!
                : Android.Net.Uri.Parse(url)?.Host ?? url;
            if (title.Length > MaxMenuTitle)
                title = title[..(MaxMenuTitle - 1)].TrimEnd() + "…";
            if (title.Length > 0)
                label = title;
            favicon = tab?.IconFor(item); // no icon yet: the globe stands in below
        }
        return MenuRow(arrow, enabled ? favicon ?? (object)Resource.Drawable.ic_globe : null, label, enabled, onClick);
    }

    /// <summary>One menu row: icon, optional page icon (bitmap or drawable id), label.</summary>
    View MenuRow(int icon, object? pageIcon, string label, bool enabled, Action onClick)
    {
        var density = Resources!.DisplayMetrics!.Density;
        int Dp(float v) => (int)(v * density);
        var foreground = new Color(GetColor(Resource.Color.chrome_foreground));

        var row = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(Dp(52));
        row.SetPadding(Dp(20), 0, Dp(20), 0);
        row.Enabled = enabled;
        row.Alpha = enabled ? 1f : 0.38f; // Android's disabled alpha
        if (enabled)
        {
            row.Clickable = true;
            row.Background = new RippleDrawable(
                ColorStateList.ValueOf(new Color(GetColor(Resource.Color.chrome_hint))), null, new ColorDrawable(Color.White));
            row.Click += (_, _) => onClick();
        }

        var iconView = new ImageView(this);
        iconView.SetImageResource(icon);
        iconView.ImageTintList = ColorStateList.ValueOf(foreground);
        row.AddView(iconView, new LinearLayout.LayoutParams(Dp(24), Dp(24)) { MarginEnd = Dp(16) });

        if (pageIcon is not null)
        {
            var page = new ImageView(this);
            page.SetScaleType(ImageView.ScaleType.FitCenter!);
            if (pageIcon is Bitmap bitmap)
            {
                page.SetImageBitmap(bitmap);
            }
            else
            {
                page.SetImageResource((int)pageIcon);
                page.ImageTintList = ColorStateList.ValueOf(new Color(GetColor(Resource.Color.chrome_hint)));
            }
            row.AddView(page, new LinearLayout.LayoutParams(Dp(20), Dp(20)) { MarginEnd = Dp(12) });
        }

        var text = new TextView(this) { Text = label };
        text.SetTextColor(foreground);
        text.SetTextSize(Android.Util.ComplexUnitType.Sp, 16);
        text.SetSingleLine(true);
        text.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        row.AddView(text, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        return row;
    }

    void ShowHistory()
    {
        HideKeyboard();
        Current?.EnsureLoaded();
        historyAdapter.Load(Current);
        var empty = historyAdapter.Count == 0;
        historyList.Visibility = empty ? ViewStates.Gone : ViewStates.Visible;
        historyEmpty.Visibility = empty ? ViewStates.Visible : ViewStates.Gone;
        historyScreen.Alpha = 0f;
        historyScreen.Visibility = ViewStates.Visible;
        historyScreen.Animate()!.Alpha(1f).SetDuration(120).Start();
        historyList.SetSelection(Math.Max(0, historyAdapter.CurrentRow - 2));
    }

    void HideHistory()
    {
        if (!HistoryVisible)
            return;
        historyScreen.Animate()!.Cancel();
        historyScreen.Visibility = ViewStates.Gone;
    }

    void ApplyHistoryColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        var hint = new Color(GetColor(Resource.Color.chrome_hint));
        historyScreen.SetBackgroundColor(chrome);
        historyTitle.SetTextColor(hint);
        historyEmpty.SetTextColor(hint);
        menuButton.ImageTintList = ColorStateList.ValueOf(new Color(GetColor(Resource.Color.chrome_foreground)));
        historyAdapter.NotifyDataSetChanged();
    }
}

/// <summary>Rows of the History page: one per back/forward entry, newest at the top.</summary>
sealed class HistoryAdapter : BaseAdapter<WebHistoryItem>
{
    readonly Context context;
    BrowserTab? tab;
    readonly List<WebHistoryItem> items = new(); // newest first
    int currentIndex = -1;                        // in WebView's order (oldest = 0)

    public HistoryAdapter(Context context) => this.context = context;

    public void Load(BrowserTab? tab)
    {
        items.Clear();
        this.tab = tab;
        var list = tab?.View.CopyBackForwardList();
        currentIndex = list?.CurrentIndex ?? -1;
        if (list is not null)
            for (var i = list.Size - 1; i >= 0; i--)
                if (list.GetItemAtIndex(i) is { } item)
                    items.Add(item);
        NotifyDataSetChanged();
    }

    int WebIndex(int row) => items.Count - 1 - row;

    public int CurrentRow => currentIndex < 0 ? 0 : items.Count - 1 - currentIndex;

    /// <summary>GoBackOrForward steps from the current entry to this row's entry.</summary>
    public int StepsTo(int row) => WebIndex(row) - currentIndex;

    public override WebHistoryItem this[int position] => items[position];
    public override int Count => items.Count;
    public override long GetItemId(int position) => position;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var view = convertView ?? LayoutInflater.From(context)!.Inflate(Resource.Layout.tab_item, parent, false)!;
        var item = items[position];
        var isCurrent = WebIndex(position) == currentIndex;

        var icon = view.FindViewById<ImageView>(Resource.Id.tab_icon)!;
        var title = view.FindViewById<TextView>(Resource.Id.tab_title)!;
        var url = view.FindViewById<TextView>(Resource.Id.tab_url)!;
        view.FindViewById(Resource.Id.tab_pin)!.Visibility = ViewStates.Gone;
        view.FindViewById(Resource.Id.tab_close)!.Visibility = ViewStates.Gone;

        var foreground = new Color(context.GetColor(Resource.Color.chrome_foreground));
        var secondary = new Color(context.GetColor(Resource.Color.chrome_hint));

        if ((tab?.IconFor(item) ?? item.Favicon) is { } favicon)
        {
            icon.ImageTintList = null;
            icon.SetImageBitmap(favicon);
        }
        else
        {
            icon.SetImageResource(Resource.Drawable.ic_globe);
            icon.ImageTintList = ColorStateList.ValueOf(secondary);
        }

        var address = item.Url ?? "";
        var pageTitle = item.Title;
        title.Text = !string.IsNullOrWhiteSpace(pageTitle) && pageTitle != address
            ? pageTitle
            : Android.Net.Uri.Parse(address)?.Host ?? address;
        title.SetTextColor(foreground);
        title.SetTypeface(null, isCurrent ? TypefaceStyle.Bold : TypefaceStyle.Normal);
        url.Text = address;
        url.SetTextColor(secondary);
        url.Visibility = ViewStates.Visible;

        // The page the tab is on: the same rounded card as the current tab in the tab list.
        int pl = view.PaddingLeft, pt = view.PaddingTop, pr = view.PaddingRight, pb = view.PaddingBottom;
        if (isCurrent)
        {
            var density = context.Resources!.DisplayMetrics!.Density;
            var card = new GradientDrawable();
            card.SetColor(context.GetColor(Resource.Color.address_background));
            card.SetCornerRadius(16 * density);
            int h = (int)(8 * density), v = (int)(2 * density);
            view.Background = new InsetDrawable(card, h, v, h, v);
        }
        else
        {
            view.Background = null;
        }
        view.SetPadding(pl, pt, pr, pb);
        return view;
    }
}
