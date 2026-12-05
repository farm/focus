using Android.Content;
using Android.Graphics;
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

/// <summary>Lists open tabs in the tab selector.</summary>
sealed class TabListAdapter : BaseAdapter<BrowserTab>
{
    readonly Context context;
    readonly IReadOnlyList<BrowserTab> tabs;
    readonly Func<int> currentIndex;
    readonly Action<BrowserTab> onClose;

    public TabListAdapter(Context context, IReadOnlyList<BrowserTab> tabs, Func<int> currentIndex, Action<BrowserTab> onClose)
    {
        this.context = context;
        this.tabs = tabs;
        this.currentIndex = currentIndex;
        this.onClose = onClose;
    }

    public override BrowserTab this[int position] => tabs[position];
    public override int Count => tabs.Count;
    public override long GetItemId(int position) => position;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var view = convertView ?? LayoutInflater.From(context)!.Inflate(Resource.Layout.tab_item, parent, false)!;
        var tab = tabs[position];

        var title = view.FindViewById<TextView>(Resource.Id.tab_title)!;
        var url = view.FindViewById<TextView>(Resource.Id.tab_url)!;
        var close = view.FindViewById<ImageButton>(Resource.Id.tab_close)!;

        var newTab = context.GetString(Resource.String.new_tab);
        title.Text = tab.Title.Length > 0 ? tab.Title : newTab;
        title.SetTypeface(null, position == currentIndex() ? TypefaceStyle.Bold : TypefaceStyle.Normal);
        url.Text = tab.Url;
        url.Visibility = tab.Url.Length > 0 && tab.Url != tab.Title ? ViewStates.Visible : ViewStates.Gone;
        close.ContentDescription = context.GetString(Resource.String.close_tab, new Java.Lang.String(title.Text ?? newTab));
        close.SetOnClickListener(new ClickListener(() => onClose(tab)));
        return view;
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
