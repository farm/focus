using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace Vanish;

// Full-screen list of open tabs, shown over the browser from the tab button.
public partial class MainActivity
{
    View tabScreen = null!;
    SwipeDismissListView tabList = null!;
    TextView tabsTitle = null!;
    EditText tabsAddress = null!;
    TabListAdapter tabAdapter = null!;
    View newTabRow = null!;

    bool TabScreenVisible => tabScreen.Visibility == ViewStates.Visible;

    void SetUpTabScreen()
    {
        tabScreen = FindViewById(Resource.Id.tab_screen)!;
        tabList = FindViewById<SwipeDismissListView>(Resource.Id.tab_list)!;
        tabsTitle = FindViewById<TextView>(Resource.Id.tabs_title)!;
        tabsAddress = FindViewById<EditText>(Resource.Id.tabs_address)!;

        tabAdapter = new TabListAdapter(this, tabs, () => current, CloseFromTabScreen, TogglePin);
        // Swipe a tab row left or right to close it (not the "New tab" footer row).
        tabList.CanSwipe = position => position < tabs.Count;
        tabList.Dismissed = position =>
        {
            if (position < tabs.Count)
                CloseFromTabScreen(tabs[position]);
        };
        // "New tab" row after the last tab. Added before the adapter is set, and as a
        // non-selectable footer so ItemClick positions keep mapping to tabs.
        newTabRow = LayoutInflater.Inflate(Resource.Layout.new_tab_row, tabList, false)!;
        newTabRow.Click += (_, _) =>
        {
            HideTabScreen();
            OpenTab(null, focusAddress: true);
        };
        tabList.AddFooterView(newTabRow, null, false);
        tabList.Adapter = tabAdapter;
        tabList.ItemClick += (_, e) =>
        {
            HideTabScreen();
            if (e.Position != current)
                SwitchTo(e.Position, 0);
        };

        // Whatever is typed in the tab screen's field opens in a new tab, or in a blank
        // tab that's already open (like the one every launch starts with).
        OnSubmit(tabsAddress, input =>
        {
            var url = AddressInput.ToUrl(input);
            if (url.Length == 0)
                return;
            HideKeyboard();
            HideTabScreen();
            var blank = Current is { } cur && IsUnused(cur) ? current : tabs.FindIndex(IsUnused);
            if (blank < 0)
            {
                OpenTab(url, focusAddress: false);
                return;
            }
            SwitchTo(blank, 0);
            tabs[blank].Load(url);
            UpdateAddressText();
        });
    }

    /// <summary>Close a tab from the list (its close button or a swipe).</summary>
    void CloseFromTabScreen(BrowserTab tab)
    {
        if (tab.Pinned)
            ForgetParked(tab.Url);
        if (tabs.Count == 1)
        {
            // Closing the last tab leaves a fresh blank one: go straight to it.
            HideTabScreen();
            CloseTab(tab);
            return;
        }
        CloseTab(tab);
        RefreshTabScreen();
    }

    /// <summary>A blank tab nothing has been loaded in yet.</summary>
    static bool IsUnused(BrowserTab tab) => tab.Url.Length == 0 && !tab.View.CanGoBack();

    void ShowTabScreen()
    {
        address.ClearFocus();
        HideKeyboard();
        RefreshTabScreen();
        tabsAddress.Text = "";
        tabScreen.Alpha = 0f;
        tabScreen.Visibility = ViewStates.Visible;
        // Keep focus off the new-tab field (and the keyboard down) until it's tapped.
        tabScreen.RequestFocus();
        tabScreen.Animate()!.Alpha(1f).SetDuration(120).Start();
        tabList.SetSelection(Math.Max(0, current));
    }

    void HideTabScreen()
    {
        if (!TabScreenVisible)
            return;
        if (tabsAddress.HasFocus)
        {
            HideKeyboard();
            tabsAddress.ClearFocus();
        }
        tabsAddress.Text = "";
        tabScreen.Animate()!.Cancel();
        tabScreen.Visibility = ViewStates.Gone;
    }

    /// <summary>Back on the tab screen: first leave the new-tab field, then the screen.</summary>
    void TabScreenBack()
    {
        if (tabsAddress.HasFocus)
        {
            HideKeyboard();
            tabsAddress.Text = "";
            tabScreen.RequestFocus();
            return;
        }
        HideTabScreen();
    }

    void RefreshTabScreen()
    {
        UpdateTabCounter();
        tabAdapter.NotifyDataSetChanged();
    }

    void ApplyTabScreenColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        var onChrome = new Color(GetColor(Resource.Color.chrome_foreground));
        var hint = new Color(GetColor(Resource.Color.chrome_hint));
        tabScreen.SetBackgroundColor(chrome);
        tabsTitle.SetTextColor(hint);
        newTabRow.FindViewById<ImageView>(Resource.Id.new_tab_row_icon)!.ImageTintList = ColorStateList.ValueOf(onChrome);
        newTabRow.FindViewById<TextView>(Resource.Id.new_tab_row_text)!.SetTextColor(onChrome);

        // Same pill as the browser's address bar.
        var fieldBg = new GradientDrawable();
        fieldBg.SetColor(GetColor(Resource.Color.address_background));
        fieldBg.SetCornerRadius(22 * Resources!.DisplayMetrics!.Density);
        tabsAddress.Background = fieldBg;
        tabsAddress.SetTextColor(onChrome);
        tabsAddress.SetHintTextColor(hint);

        tabList.SetSwipeColors(new Color(GetColor(Resource.Color.swipe_close)), Color.White);

        tabAdapter.NotifyDataSetChanged();
    }
}
