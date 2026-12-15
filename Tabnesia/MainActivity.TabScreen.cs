using Android.App;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace Tabnesia;

// Full-screen list of open tabs, shown over the browser from the tab button.
public partial class MainActivity
{
    View tabScreen = null!;
    SwipeDismissListView tabList = null!;
    TextView tabsTitle = null!;
    EditText tabsAddress = null!;
    TabListAdapter tabAdapter = null!;
    View newTabRow = null!;
    ImageButton tabsMenu = null!;

    bool TabScreenVisible => tabScreen.Visibility == ViewStates.Visible;

    void SetUpTabScreen()
    {
        tabScreen = FindViewById(Resource.Id.tab_screen)!;
        tabList = FindViewById<SwipeDismissListView>(Resource.Id.tab_list)!;
        tabsTitle = FindViewById<TextView>(Resource.Id.tabs_title)!;
        tabsAddress = FindViewById<EditText>(Resource.Id.tabs_address)!;
        tabsMenu = FindViewById<ImageButton>(Resource.Id.tabs_menu)!;
        tabsMenu.Click += (_, _) => ShowTabsMenu();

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
                SwitchTo(e.Position);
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
            SwitchTo(blank);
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

    /// <summary>
    /// The tab screen's "..." menu, for all tabs at once: close all, close the others,
    /// keep all, stop keeping all. A card dropping down from the button, rows as in the
    /// browser's menu; each is disabled when it would change nothing.
    /// </summary>
    void ShowTabsMenu()
    {
        if (tabsAddress.HasFocus)
        {
            HideKeyboard();
            tabsAddress.ClearFocus();
            tabScreen.RequestFocus();
        }
        var density = Resources!.DisplayMetrics!.Density;
        var sheet = new LinearLayout(this) { Orientation = Android.Widget.Orientation.Vertical };
        var pad = (int)(8 * density);
        sheet.SetPadding(0, pad, 0, pad);
        var card = new GradientDrawable();
        card.SetColor(GetColor(Resource.Color.address_background));
        card.SetCornerRadius(20 * density);
        // A faint outline: the current tab's row is the same colour as the card, and the menu drops over it.
        var hint = new Color(GetColor(Resource.Color.chrome_hint));
        card.SetStroke(Math.Max(1, (int)density), Color.Argb(70, hint.R, hint.G, hint.B));
        sheet.Background = card;

        var popup = new PopupWindow(sheet, (int)(280 * density), ViewGroup.LayoutParams.WrapContent, true)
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

        var cur = Current;
        sheet.AddView(MenuRow(Resource.Drawable.ic_close, null, GetString(Resource.String.close_all_tabs),
            tabs.Count > 1 || tabs.Any(t => !IsUnused(t)), () => Run(() => ConfirmClose(tabs.ToList(), Resource.String.close_all_tabs_confirm))));
        sheet.AddView(MenuRow(Resource.Drawable.ic_close, null, GetString(Resource.String.close_other_tabs),
            tabs.Count > 1, () => Run(() => ConfirmClose(tabs.Where(t => t != cur).ToList(), Resource.String.close_other_tabs_confirm))));
        sheet.AddView(MenuRow(Resource.Drawable.ic_pin_filled, null, GetString(Resource.String.pin_all_tabs),
            tabs.Any(t => t.Url.Length > 0 && !t.Pinned), () => Run(() => PinAllTabs(true))));
        sheet.AddView(MenuRow(Resource.Drawable.ic_pin, null, GetString(Resource.String.unpin_all_tabs),
            tabs.Any(t => t.Pinned), () => Run(() => PinAllTabs(false))));

        popup.ShowAsDropDown(tabsMenu, 0, 0, GravityFlags.End);
    }

    /// <summary>
    /// Closes several tabs, asking first when there is more than one: Undo brings back only
    /// one tab, so this can't be taken back. A single tab closes as usual, with Undo.
    /// </summary>
    void ConfirmClose(List<BrowserTab> victims, int question)
    {
        if (victims.Count <= 1)
        {
            foreach (var tab in victims)
                CloseFromTabScreen(tab);
            return;
        }
        var builder = new AlertDialog.Builder(this, Android.Resource.Style.ThemeDeviceDefaultDialogAlert)!
            .SetTitle(GetString(question, victims.Count))!
            .SetPositiveButton(GetString(Resource.String.close), (_, _) => CloseTabs(victims))!
            .SetNegativeButton(GetString(Resource.String.cancel), (_, _) => { })!;
        if (victims.Any(t => t.Pinned))
            builder.SetMessage(Resource.String.close_confirm_pinned);
        builder.Show();
    }

    void CloseTabs(List<BrowserTab> victims)
    {
        // Undo covers the last single close only; it would bring one of these back alone.
        HideUndoBar();
        FinishClosed();
        var cur = Current;
        var all = victims.Count >= tabs.Count;
        if (all)
            HideTabScreen(); // straight to the fresh blank tab that replaces them
        // The current tab last, so closing it never shows (and loads) a tab about to close.
        foreach (var tab in victims.OrderBy(t => t == cur))
        {
            if (tab.Pinned)
                ForgetParked(tab.Url);
            CloseTab(tab, undoable: false);
        }
        if (!all)
            RefreshTabScreen();
    }

    /// <summary>Pin (or unpin) every tab with a page in it.</summary>
    void PinAllTabs(bool pin)
    {
        foreach (var tab in tabs)
        {
            if (pin && tab.Url.Length == 0)
                continue; // nothing to reopen
            tab.Pinned = pin;
        }
        if (!pin)
            parkedKept.Clear(); // pinned tabs closed with Back would still reopen next time
        SaveKept();
        tabAdapter.NotifyDataSetChanged();
        ShowAddressIcon(Current); // the bar shows whether the current tab is kept
        Toast.MakeText(this, pin ? Resource.String.tabs_pinned : Resource.String.tabs_unpinned, ToastLength.Short)!.Show();
    }

    /// <summary>A blank tab nothing has been loaded in yet.</summary>
    static bool IsUnused(BrowserTab tab) => tab.Url.Length == 0 && !tab.View.CanGoBack();

    void ShowTabScreen()
    {
        if (Current is { } shown)
            TakeSnapshot(shown); // while it is still on screen, for swiping back to it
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
        tabsMenu.ImageTintList = ColorStateList.ValueOf(onChrome);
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
