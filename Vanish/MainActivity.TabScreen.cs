using Android.Content.Res;
using Android.Graphics;
using Android.Views;
using Android.Widget;

namespace Vanish;

// Full-screen list of open tabs, shown over the browser from the tab button.
public partial class MainActivity
{
    View tabScreen = null!;
    ListView tabList = null!;
    TextView tabsTitle = null!;
    ImageButton tabsBack = null!;
    ImageButton tabsNew = null!;
    TabListAdapter tabAdapter = null!;
    View newTabRow = null!;

    bool TabScreenVisible => tabScreen.Visibility == ViewStates.Visible;

    void SetUpTabScreen()
    {
        tabScreen = FindViewById(Resource.Id.tab_screen)!;
        tabList = FindViewById<ListView>(Resource.Id.tab_list)!;
        tabsTitle = FindViewById<TextView>(Resource.Id.tabs_title)!;
        tabsBack = FindViewById<ImageButton>(Resource.Id.tabs_back)!;
        tabsNew = FindViewById<ImageButton>(Resource.Id.tabs_new)!;

        tabAdapter = new TabListAdapter(this, tabs, () => current, tab =>
        {
            if (tabs.Count == 1)
            {
                // Closing the last tab leaves a fresh blank one: go straight to it.
                HideTabScreen();
                CloseTab(tab);
                return;
            }
            CloseTab(tab);
            RefreshTabScreen();
        });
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

        tabsBack.Click += (_, _) => HideTabScreen();
        tabsNew.Click += (_, _) =>
        {
            HideTabScreen();
            OpenTab(null, focusAddress: true);
        };
    }

    void ShowTabScreen()
    {
        address.ClearFocus();
        HideKeyboard();
        RefreshTabScreen();
        tabScreen.Alpha = 0f;
        tabScreen.Visibility = ViewStates.Visible;
        tabScreen.Animate()!.Alpha(1f).SetDuration(120).Start();
        tabList.SetSelection(Math.Max(0, current));
    }

    void HideTabScreen()
    {
        if (!TabScreenVisible)
            return;
        tabScreen.Animate()!.Cancel();
        tabScreen.Visibility = ViewStates.Gone;
    }

    void RefreshTabScreen()
    {
        tabsTitle.Text = Resources!.GetQuantityString(Resource.Plurals.tab_count_title, tabs.Count, tabs.Count);
        tabAdapter.NotifyDataSetChanged();
    }

    void ApplyTabScreenColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        var onChrome = new Color(GetColor(Resource.Color.chrome_foreground));
        tabScreen.SetBackgroundColor(chrome);
        tabsTitle.SetTextColor(onChrome);
        tabsBack.ImageTintList = ColorStateList.ValueOf(onChrome);
        tabsNew.ImageTintList = ColorStateList.ValueOf(onChrome);
        newTabRow.FindViewById<ImageView>(Resource.Id.new_tab_row_icon)!.ImageTintList = ColorStateList.ValueOf(onChrome);
        newTabRow.FindViewById<TextView>(Resource.Id.new_tab_row_text)!.SetTextColor(onChrome);
        tabAdapter.NotifyDataSetChanged();
    }
}
