using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Views;
using Android.Views.InputMethods;
using Android.Webkit;
using Android.Widget;

namespace Tabnesia;

[Activity(
    Label = "${appLabel}", // set in Tabnesia.csproj
    MainLauncher = true,
    Exported = true,
    Theme = "@style/AppTheme",
    LaunchMode = LaunchMode.SingleTask,
    WindowSoftInputMode = SoftInput.AdjustResize,
    // Handle these ourselves so tabs (live WebViews) survive rotation, resizing and
    // light/dark switches. Nothing is ever saved to a Bundle.
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden |
                           ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density)]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataSchemes = new[] { "http", "https" })]
public partial class MainActivity : Activity, ITabHost
{
    const int FileChooserRequest = 1001;

    readonly List<BrowserTab> tabs = new();
    int current = -1;

    View root = null!;
    FrameLayout webContainer = null!;
    View bottomBar = null!;
    ProgressBar progress = null!;
    TextView tabButton = null!;
    EditText address = null!;
    ImageView addressIcon = null!;

    View? fullscreenView;
    WebChromeClient.ICustomViewCallback? fullscreenCallback;
    IValueCallback? fileCallback;

    BrowserTab? Current => current >= 0 && current < tabs.Count ? tabs[current] : null;

    bool IsNight => (Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Deliberately ignore any saved state: a fresh start every time.
        base.OnCreate(null);

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            SetRecentsScreenshotEnabled(false); // don't leak page content into the Recents thumbnail

        SetContentView(Resource.Layout.activity_main);
        root = FindViewById(Resource.Id.root)!;
        webContainer = FindViewById<FrameLayout>(Resource.Id.web_container)!;
        bottomBar = FindViewById(Resource.Id.bottom_bar)!;
        progress = FindViewById<ProgressBar>(Resource.Id.progress)!;
        tabButton = FindViewById<TextView>(Resource.Id.tab_button)!;
        address = FindViewById<EditText>(Resource.Id.address)!;
        addressIcon = FindViewById<ImageView>(Resource.Id.address_icon)!;
        SetUpPinBadge();

        SetUpWindow();
        SetUpAddressBar();
        SetUpTabSwipe();
        SetUpTabScreen();
        SetUpUndo();
        SetUpHistory();
        SetUpSettings();
        SetUpAbout();
        SetUpRefresh();
        SetUpDim();
        SetUpLock();

        tabButton.Click += (_, _) => ShowTabScreen();

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackCallback(HandleBack));

        ApplyColors();

        // Tabs the user kept from earlier sessions come back in front of the fresh tab
        // (reachable from the tab list or by swiping), and load only when first shown.
        foreach (var entry in PinnedTabs.Load(FilesDir!.AbsolutePath))
        {
            var kept = CreateTab(null);
            kept.Pinned = true;
            kept.Restore(entry);
            tabs.Add(kept);
        }

        var hasKept = tabs.Count > 0;
        var url = UrlFromIntent(Intent);
        OpenTab(url, focusAddress: url is null);

        // Kept tabs are there to see: lock. A blank start (or just a link opened from
        // another app) has nothing from earlier to hide.
        if (hasKept)
            Lock();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        var url = UrlFromIntent(intent);
        if (url is not null)
        {
            // Whatever covers the page would hide the link's new tab too.
            HideFullscreen();
            HideAbout();
            HideSettings();
            HideHistory();
            HideTabScreen();
            OpenTab(url, focusAddress: false);
        }
    }

    static string? UrlFromIntent(Intent? intent)
    {
        if (intent?.Action != Intent.ActionView)
            return null;
        return UrlPolicy.IsWeb(intent.Data?.Scheme) ? intent.DataString : null;
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (ResumeLocked())
            return; // the page stays paused (no sound, no scripts) until unlocked
        Current?.View.OnResume();
        Current?.View.ResumeTimers();
    }

    protected override void OnPause()
    {
        AdBlocker.SaveHits();
        Current?.View.OnPause();
        Current?.View.PauseTimers();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (!IsFinishing)
        {
            base.OnDestroy();
            return;
        }

        // The app is being closed: erase everything, then end the process so no
        // in-memory state (WebView caches, renderer, JS heaps) outlives the session.
        try
        {
            SaveKept(); // the latest addresses/titles of kept tabs
            AdBlocker.SaveHits();
            if (closed is { } pending)
                tabs.Add(pending.Tab); // a tab waiting on Undo gets wiped with the rest
            closed = null;
            DataWiper.WipeRuntime(this, tabs.Select(t => t.View));
            foreach (var tab in tabs)
                tab.Destroy();
            tabs.Clear();
            DataWiper.WipeDisk(this);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Tabnesia", $"Wipe on exit failed: {ex}");
        }

        base.OnDestroy();
        Android.OS.Process.KillProcess(Android.OS.Process.MyPid());
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        OnSystemConfigurationChanged(newConfig);
        ApplyColors(); // light/dark may have changed
    }

    // ---------------------------------------------------------------- window & theme

    void SetUpWindow()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // Draw edge-to-edge on every version that supports it (Android 15+ enforces
            // it anyway) and pad for system bars + keyboard ourselves.
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
#pragma warning disable CA1422 // only called below 35, where it is still the way to opt in
                Window!.SetDecorFitsSystemWindows(false);
#pragma warning restore CA1422
            }
            root.SetOnApplyWindowInsetsListener(new InsetsListener(ApplyInsets));
            // We paint behind the bars ourselves; the system's contrast scrim would keep
            // the launch theme's colour and look wrong after a light/dark switch.
            Window!.NavigationBarContrastEnforced = false;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
    WindowInsets ApplyInsets(View v, WindowInsets insets)
    {
        var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
        var ime = insets.GetInsets(WindowInsets.Type.Ime());
        statusBarHeight = insets.GetInsetsIgnoringVisibility(WindowInsets.Type.StatusBars()).Top;
        // Full screen runs up to the top edge, around the camera.
        var fullScreen = AppSettings.FullScreen && !insets.IsVisible(WindowInsets.Type.StatusBars());
        var top = fullScreen ? 0 : bars.Top;
        PlaceTitles(fullScreen ? insets : null, bars);
        v.SetPadding(bars.Left, top, bars.Right, Math.Max(bars.Bottom, ime.Bottom));
        SetKeyboardUp(insets.IsVisible(WindowInsets.Type.Ime()));
        return WindowInsets.Consumed!;
    }

    /// <summary>The titles' text starts this far (dp) below the top of their screens.</summary>
    const float TitleTopDp = 16;

    /// <summary>Fits the top row of our own screens around the camera and the rounded corners.</summary>
    /// <param name="insets">The window's in full screen; null otherwise, when the status bar keeps the row clear of both.</param>
    /// <param name="padding">What already keeps our screens off the sides.</param>
    [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
    void PlaceTitles(WindowInsets? insets, Insets padding)
    {
        var (left, right, height) = (0, 0, 0);
        if (insets?.DisplayCutout?.BoundingRectTop is { } camera)
        {
            // The area has some air around the camera already: start titles just past it, as the
            // status bar does its clock, not their whole 20 dp of padding further.
            (left, right) = TopRow.CameraMargins(camera.Left, camera.Right, Resources!.DisplayMetrics!.WidthPixels, (int)Dp(16));
            // Beside the camera, the row is at least as tall, so that what follows is clear of it too.
            height = left + right > 0 ? camera.Bottom : 0;
        }
        if (insets is not null && OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            int Corner(int position) => TopRow.CornerMargin(insets.GetRoundedCorner(position)?.Radius ?? 0, (int)Dp(TitleTopDp));
            left = Math.Max(left, Corner((int)RoundedCornerPosition.TopLeft) - padding.Left);
            right = Math.Max(right, Corner((int)RoundedCornerPosition.TopRight) - padding.Right);
        }
        foreach (var row in new[] { (View)tabsTitle.Parent!, historyTitle, settingsTitle, aboutTitle })
        {
            var layout = (ViewGroup.MarginLayoutParams)row.LayoutParameters!;
            (layout.LeftMargin, layout.RightMargin) = (left, right);
            row.LayoutParameters = layout;
            if (row is TextView title)
                title.SetMinHeight(height);
            else
                row.SetMinimumHeight(height);
        }
    }

#pragma warning disable CA1422 // status/nav bar colour & SystemUiVisibility: only used where still effective
    void ApplyColors()
    {
        var chrome = GetColor(Resource.Color.chrome_background);
        var onChrome = GetColor(Resource.Color.chrome_foreground);
        var field = GetColor(Resource.Color.address_background);
        var hint = GetColor(Resource.Color.chrome_hint);
        var accent = GetColor(Resource.Color.accent);
        var page = GetColor(Resource.Color.page_background);
        var density = Resources!.DisplayMetrics!.Density;

        root.SetBackgroundColor(new Color(chrome));
        bottomBar.SetBackgroundColor(new Color(chrome));
        webContainer.SetBackgroundColor(new Color(page));

        var fieldBg = new GradientDrawable();
        fieldBg.SetColor(field);
        fieldBg.SetCornerRadius(22 * density);
        address.Background = fieldBg;
        address.SetTextColor(new Color(onChrome));
        address.SetHintTextColor(new Color(hint));
        ShowAddressIcon(Current); // the globe takes the theme's colour

        var counter = new GradientDrawable();
        counter.SetStroke((int)Math.Round(2 * density), new Color(onChrome));
        counter.SetCornerRadius(5 * density);
        var inset = (int)(10 * density);
        tabButton.Background = new InsetDrawable(counter, inset);
        tabButton.SetTextColor(new Color(onChrome));

        ApplyTabScreenColors();
        ApplyUndoColors();
        ApplyHistoryColors();
        ApplySettingsColors();
        ApplyAboutColors();
        ApplyRefreshColors();
        ApplyLockColors();
        progress.ProgressTintList = ColorStateList.ValueOf(new Color(accent));
        progress.ProgressBackgroundTintList = ColorStateList.ValueOf(new Color(chrome));

        foreach (var tab in tabs)
            tab.PaintBackground(new Color(page));

        var light = !IsNight;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var lightBars = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window!.InsetsController?.SetSystemBarsAppearance(light ? lightBars : 0, lightBars);
        }
        else
        {
            Window!.SetStatusBarColor(new Color(chrome));
            Window.SetNavigationBarColor(new Color(chrome));
            var flags = SystemUiFlags.LightStatusBar | (OperatingSystem.IsAndroidVersionAtLeast(26) ? SystemUiFlags.LightNavigationBar : 0);
            var vis = Window.DecorView.SystemUiFlags;
            Window.DecorView.SystemUiFlags = light ? vis | flags : vis & ~flags;
        }
    }
#pragma warning restore CA1422


    // ---------------------------------------------------------------- address bar

    /// <summary>Calls <paramref name="submit"/> with the field's text when the keyboard's enter/go key is pressed.</summary>
    static void OnSubmit(EditText field, Action<string?> submit)
    {
        field.EditorAction += (_, e) =>
        {
            // Keyboards differ in what their enter key sends despite actionGo: Go, Done
            // (e.g. SwiftKey's tick), Search, Send, Next, or a raw Enter key event.
            if (e.Event is { } key)
            {
                // Hardware/raw Enter arrives as Down then Up: act once, swallow both.
                if (key.KeyCode != Keycode.Enter)
                {
                    e.Handled = false;
                    return;
                }
                if (key.Action == KeyEventActions.Down)
                    submit(field.Text);
                e.Handled = true;
                return;
            }

            if (e.ActionId is ImeAction.Go or ImeAction.Done or ImeAction.Search or ImeAction.Send
                or ImeAction.Next or ImeAction.Unspecified)
            {
                submit(field.Text);
                e.Handled = true;
            }
            else
            {
                e.Handled = false;
            }
        };
    }

    void SetUpAddressBar()
    {
        OnSubmit(address, Navigate);

        address.FocusChange += (_, e) =>
        {
            if (!e.HasFocus)
            {
                HideKeyboard();
                UpdateAddressText();
            }
        };
        // Taps and swipes on the bar: MainActivity.TabSwipe.cs.
    }

    void Navigate(string? input)
    {
        var url = AddressInput.ToUrl(input);
        if (url.Length == 0 || Current is not { } tab)
            return;
        tab.Load(url);
        address.ClearFocus();
        tab.View.RequestFocus();
    }

    void UpdateAddressText()
    {
        if (!address.HasFocus)
            address.Text = Current?.Url ?? "";
        ShowAddressIcon(Current);
    }

    /// <summary>The favicon at the left of the address bar: the page's own, or a globe until it has one.</summary>
    void ShowAddressIcon(BrowserTab? tab)
    {
        if (tab?.Favicon is { } favicon)
        {
            addressIcon.ImageTintList = null;
            addressIcon.SetImageBitmap(favicon);
        }
        else
        {
            addressIcon.SetImageResource(Resource.Drawable.ic_globe);
            addressIcon.ImageTintList = ColorStateList.ValueOf(new Color(GetColor(Resource.Color.chrome_hint)));
        }
        ApplyPinnedLook(tab);
    }

    /// <summary>Kept tabs closed with Back this session: still saved, so they reopen next launch.</summary>
    readonly List<KeptEntry> parkedKept = new();

    /// <summary>The tab shown before the current one, for Back to return to.</summary>
    BrowserTab? lastViewed;

    void SaveKept() => PinnedTabs.Save(FilesDir!.AbsolutePath,
        tabs.Where(t => t.Pinned && t.Url.Length > 0).Select(t => t.ToKeptEntry()).ToList(), parkedKept);

    /// <summary>The user explicitly let go of this address: don't bring it back from the parked list either.</summary>
    void ForgetParked(string url) => parkedKept.RemoveAll(p => p.Url == url);

    void TogglePin(BrowserTab tab)
    {
        if (tab.Url.Length == 0)
            return;
        tab.Pinned = !tab.Pinned;
        if (!tab.Pinned)
            ForgetParked(tab.Url);
        SaveKept();
        if (TabScreenVisible)
            tabAdapter.NotifyDataSetChanged();
        if (tab == Current)
            ShowAddressIcon(tab); // the bar shows whether it is kept
        Toast.MakeText(this, tab.Pinned ? Resource.String.tab_pinned : Resource.String.tab_unpinned, ToastLength.Short)!.Show();
    }

    void ShowKeyboard()
    {
        if (locked)
            return; // typing must not reach the hidden address bar
        address.RequestFocus();
        // Give a just-dismissed dialog time to hand window focus back.
        address.PostDelayed(() =>
        {
            if (locked)
                return;
            address.RequestFocus();
            var imm = (InputMethodManager?)GetSystemService(InputMethodService);
            imm?.ShowSoftInput(address, ShowFlags.Implicit);
        }, 150);
    }

    void HideKeyboard()
    {
        var imm = (InputMethodManager?)GetSystemService(InputMethodService);
        imm?.HideSoftInputFromWindow(address.WindowToken, HideSoftInputFlags.None);
    }

    // ---------------------------------------------------------------- tabs

    BrowserTab CreateTab(BrowserTab? opener)
    {
        var tab = new BrowserTab(this, this) { Opener = opener };
        tab.PaintBackground(new Color(GetColor(Resource.Color.page_background)));
        RegisterForContextMenu(tab.View); // long-press menu on links/images
        return tab;
    }

    BrowserTab OpenTab(string? url, bool focusAddress, BrowserTab? opener = null, bool background = false)
    {
        var tab = CreateTab(opener);
        var index = TabRules.InsertIndex(tabs, opener);
        tabs.Insert(index, tab);

        if (background && current >= 0)
        {
            if (index <= current)
                current++;
            UpdateChrome();
        }
        else
        {
            ShowTab(index);
        }

        if (url is not null)
            tab.Load(url);
        UpdateAddressText();
        if (focusAddress && !background)
            ShowKeyboard();
        return tab;
    }

    /// <summary>
    /// Closes a tab. Unless <paramref name="undoable"/> is false (or the tab was blank),
    /// it stays alive off-screen for a few seconds behind an Undo bar.
    /// </summary>
    void CloseTab(BrowserTab tab, bool undoable = true, bool parked = false)
    {
        var index = tabs.IndexOf(tab);
        if (index < 0)
            return;

        var wasCurrent = index == current;
        var opener = tab.Opener;
        tabs.RemoveAt(index);
        foreach (var t in tabs.Where(t => t.Opener == tab))
            t.Opener = null;
        ParkFocus();
        if (undoable && !tab.IsUnused)
            RememberClosed(tab, index, wasCurrent, parked);
        else
        {
            ForgetSnapshot(tab);
            tab.Destroy();
        }
        if (tab.Pinned)
            SaveKept(); // closing a kept tab stops keeping it (unless Back parked it)

        if (tabs.Count == 0)
        {
            current = -1;
            autoBlank = OpenTab(null, focusAddress: true);
            return;
        }

        if (wasCurrent)
        {
            var next = TabRules.IndexAfterClose(tabs, index, opener, lastViewed);
            current = -1;
            ShowTab(next);
        }
        else
        {
            if (index < current)
                current--;
            UpdateChrome();
        }
    }

    void ShowTab(int index)
    {
        var previous = Current;
        if (previous is not null && !previous.IsDestroyed && index != current)
            previous.View.OnPause();
        if (previous is not null && previous != tabs[index])
            lastViewed = previous;
        else if (lastViewed == tabs[index])
            lastViewed = null;

        if (previous is not null && previous != tabs[index])
            TakeSnapshot(previous); // for swiping back to it

        var editing = address.HasFocus;
        ParkFocus();
        webContainer.RemoveAllViews();
        current = index;
        var tab = tabs[index];
        webContainer.AddView(tab.View);
        tab.EnsureLoaded(); // a kept tab from last time loads on first view
        tab.View.OnResume();
        if (!editing)
            tab.View.RequestFocus();
        UpdateChrome();
    }

    /// <summary>
    /// Removing the focused WebView would hand focus to the next focusable view, the
    /// address bar, which would select its text and stop it tracking the page. Park
    /// focus on the page container first (unless the user is typing in the bar).
    /// </summary>
    void ParkFocus()
    {
        if (!address.HasFocus)
            webContainer.RequestFocus();
    }

    /// <summary>Switch to the tab at <paramref name="index"/> (from the tab list; swipes: MainActivity.TabSwipe.cs).</summary>
    void SwitchTo(int index)
    {
        if (index != current)
            ShowTab(index);
    }

    int shownTabCount = -1;

    /// <summary>
    /// The tab button and the tab screen's heading count tabs in use: blank tabs nothing
    /// has loaded in don't count.
    /// </summary>
    void UpdateTabCounter()
    {
        var count = TabRules.CountUsed(tabs);
        if (count == shownTabCount)
            return;
        shownTabCount = count;
        tabButton.Text = TabRules.CounterText(count);
        tabButton.ContentDescription = GetString(Resource.String.tab_count, count);
        tabsTitle.Text = Resources!.GetQuantityString(Resource.Plurals.tab_count_title, count, count);
    }

    void UpdateChrome()
    {
        UpdateTabCounter();
        // The tab list must hear about every change to `tabs`, even while hidden: ListView
        // throws if it finds the count changed behind its back on its next layout.
        tabAdapter.NotifyDataSetChanged();
        UpdateAddressText();
        UpdateProgress();
    }

    void UpdateProgress()
    {
        var p = Current?.Progress ?? 100;
        progress.Progress = p;
        progress.Visibility = p < 100 ? ViewStates.Visible : ViewStates.Invisible;
        UpdateRefresh();
    }

    // ---------------------------------------------------------------- back

    void HandleBack()
    {
        if (locked)
        {
            MoveTaskToBack(true); // leave, but keep the tabs (closing would erase them)
            return;
        }
        if (fullscreenView is not null)
        {
            HideFullscreen();
            return;
        }
        if (AboutVisible)
        {
            HideAbout();
            return;
        }
        if (SettingsVisible)
        {
            HideSettings();
            return;
        }
        if (HistoryVisible)
        {
            HideHistory();
            return;
        }
        if (TabScreenVisible)
        {
            TabScreenBack();
            return;
        }
        if (address.HasFocus)
        {
            address.ClearFocus();
            return;
        }
        if (Current is { } tab)
        {
            if (tab.View.CanGoBack())
            {
                tab.View.GoBack();
                return;
            }
            // Back past a tab's first page closes the tab and returns to the previous one.
            if (tabs.Count > 1)
            {
                // A kept tab closed this way is only gone for this session: it still
                // reopens next launch. Its close button, a swipe or the pin forget it.
                var park = tab.Pinned && tab.Url.Length > 0;
                if (park)
                    parkedKept.Add(tab.ToKeptEntry()); // with its history
                CloseTab(tab, parked: park);
                return;
            }
        }
        // Back from the last tab: close the app, which erases everything.
        FinishAndRemoveTask();
    }

    // Only called below Android 13; newer versions use the OnBackInvokedDispatcher callback.
    public override void OnBackPressed() => HandleBack();

    // ---------------------------------------------------------------- ITabHost

    void ITabHost.OnTabChanged(BrowserTab tab)
    {
        if (TabScreenVisible)
            tabAdapter.NotifyDataSetChanged(); // titles/favicons arriving for any tab
        if (tab.Pinned)
            SaveKept(); // a kept tab follows its navigation (writes only on change)
        UpdateTabCounter(); // a blank tab starts counting once something loads in it
        if (tab != Current)
            return;
        UpdateAddressText();
        UpdateProgress();
    }

    void ITabHost.OnNewWindowRequested(BrowserTab opener, Android.OS.Message resultMsg)
    {
        var tab = OpenTab(null, focusAddress: false, opener: opener);
        var transport = resultMsg.Obj!.JavaCast<WebView.WebViewTransport>()!;
        transport.WebView = tab.View;
        resultMsg.SendToTarget();
    }

    // The page closed itself (window.close()): nothing the user would want undone.
    void ITabHost.OnCloseWindowRequested(BrowserTab tab) => CloseTab(tab, undoable: false);

    void ITabHost.OnRendererGone(BrowserTab tab)
    {
        // The renderer crashed or was killed for memory; replace the dead WebView in place.
        var index = tabs.IndexOf(tab);
        if (index < 0)
            return;
        var url = tab.Url;
        var wasCurrent = index == current;
        ParkFocus();
        ForgetSnapshot(tab);
        tab.Destroy();

        var replacement = CreateTab(tab.Opener);
        replacement.Pinned = tab.Pinned;
        tabs[index] = replacement;
        foreach (var t in tabs.Where(t => t.Opener == tab))
            t.Opener = replacement;
        if (wasCurrent)
        {
            current = -1;
            ShowTab(index);
        }
        if (url.Length > 0)
            replacement.Load(url);
    }

    void ITabHost.OpenExternal(BrowserTab tab, string url)
    {
        try
        {
            if (url.StartsWith("intent:", StringComparison.OrdinalIgnoreCase))
            {
                var intent = Intent.ParseUri(url, IntentUriType.Scheme)!;
                // Never let a web page target a specific component.
                intent.AddCategory(Intent.CategoryBrowsable);
                intent.SetComponent(null);
                intent.Selector = null;
                try
                {
                    StartActivity(intent);
                }
                catch (ActivityNotFoundException)
                {
                    var fallback = intent.GetStringExtra("browser_fallback_url");
                    if (fallback is not null && fallback.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        tab.Load(fallback);
                    else
                        Toast.MakeText(this, Resource.String.no_app, ToastLength.Short)!.Show();
                }
                return;
            }

            var view = new Intent(Intent.ActionView, Android.Net.Uri.Parse(url));
            view.AddCategory(Intent.CategoryBrowsable);
            StartActivity(view);
        }
        catch (Exception ex) when (ex is ActivityNotFoundException or Java.Net.URISyntaxException)
        {
            Toast.MakeText(this, Resource.String.no_app, ToastLength.Short)!.Show();
        }
    }

    public void ShowFullscreen(View view, WebChromeClient.ICustomViewCallback callback)
    {
        if (fullscreenView is not null)
        {
            callback.OnCustomViewHidden();
            return;
        }
        fullscreenView = view;
        fullscreenCallback = callback;
        view.SetBackgroundColor(Color.Black);
        ((ViewGroup)Window!.DecorView).AddView(view, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        ApplySystemBars();
    }

    public void HideFullscreen()
    {
        if (fullscreenView is null)
            return;
        ((ViewGroup)Window!.DecorView).RemoveView(fullscreenView);
        fullscreenView = null;
        ApplySystemBars();
        fullscreenCallback?.OnCustomViewHidden();
        fullscreenCallback = null;
    }

#pragma warning disable CA1422
    /// <summary>
    /// Hides the bars that should be hidden now: both during fullscreen video, only the status bar
    /// with the Full screen setting. A swipe from the edge shows a hidden bar for a moment.
    /// </summary>
    void ApplySystemBars()
    {
        var video = fullscreenView is not null;
        var hideStatus = video || AppSettings.FullScreen;

        // Use the space around the camera too, or a hidden status bar leaves an empty strip there.
        // Android 15+ always does.
        if (OperatingSystem.IsAndroidVersionAtLeast(28) && !OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            var attributes = Window!.Attributes!;
            attributes.LayoutInDisplayCutoutMode = AppSettings.FullScreen ? LayoutInDisplayCutoutMode.ShortEdges : LayoutInDisplayCutoutMode.Default;
            Window.Attributes = attributes;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var controller = Window!.InsetsController;
            if (controller is null) return;
            controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
            void Set(int bar, bool hidden)
            {
                if (hidden) controller.Hide(bar);
                else controller.Show(bar);
            }
            Set(WindowInsets.Type.StatusBars(), hideStatus);
            Set(WindowInsets.Type.NavigationBars(), video);
            root.RequestApplyInsets(); // the setting also changes the padding
        }
        else
        {
            var vis = Window!.DecorView.SystemUiFlags & ~(SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation | SystemUiFlags.ImmersiveSticky);
            if (hideStatus)
                vis |= SystemUiFlags.Fullscreen | SystemUiFlags.ImmersiveSticky;
            if (video)
                vis |= SystemUiFlags.HideNavigation;
            Window.DecorView.SystemUiFlags = vis;
        }
    }
#pragma warning restore CA1422

    public bool ShowFileChooser(IValueCallback callback, WebChromeClient.FileChooserParams parameters)
    {
        fileCallback?.OnReceiveValue(null);
        fileCallback = callback;
        try
        {
            StartActivityForResult(parameters.CreateIntent(), FileChooserRequest);
            leavingForChooser = true;
            return true;
        }
        catch (ActivityNotFoundException)
        {
            fileCallback = null;
            return false;
        }
    }

    protected override void OnActivityResult(int requestCode, [GeneratedEnum] Result resultCode, Intent? data)
    {
        if (HandleUnlockResult(requestCode, resultCode))
            return;
        if (requestCode != FileChooserRequest)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            return;
        }
        var uris = WebChromeClient.FileChooserParams.ParseResult((int)resultCode, data);
        Java.Lang.Object? value = uris is null
            ? null
            : new Java.Lang.Object(JNIEnv.NewArray(uris), JniHandleOwnership.TransferLocalRef);
        fileCallback?.OnReceiveValue(value);
        fileCallback = null;
        leavingForChooser = false;
    }
}
