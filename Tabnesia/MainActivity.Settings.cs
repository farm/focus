using Android.App;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Graphics;
using Android.Views;
using Android.Text;
using Android.Text.Method;
using Android.Text.Style;
using Android.Widget;

namespace Tabnesia;

// The Settings page, opened from the bottom of the "..." menu.
public partial class MainActivity
{
    View settingsScreen = null!;
    TextView settingsTitle = null!;
    TextView[] settingsHeaders = null!;
    TextView lockTitle = null!;
    TextView lockSummary = null!;
    Switch lockSwitch = null!;
    TextView fullScreenTitle = null!;
    TextView fullScreenSummary = null!;
    Switch fullScreenSwitch = null!;
    ListSetting[] listSettings = null!; // EasyList, EasyPrivacy, the Cookie List
    TextView themeTitle = null!;
    View themeChoices = null!;
    (AppTheme Theme, TextView View)[] themeButtons = null!;

    // The phone's own light/dark bits; below Android 12 we override them in our Resources.
    UiMode systemNight;

    bool SettingsVisible => settingsScreen.Visibility == ViewStates.Visible;

    void SetUpSettings()
    {
        AppSettings.Load(FilesDir!.AbsolutePath);
        settingsScreen = FindViewById(Resource.Id.settings_screen)!;
        settingsTitle = FindViewById<TextView>(Resource.Id.settings_title)!;
        settingsHeaders = new[] { Resource.Id.settings_header_appearance, Resource.Id.settings_header_security, Resource.Id.settings_header_privacy }
            .Select(id => FindViewById<TextView>(id)!).ToArray();
        lockTitle = FindViewById<TextView>(Resource.Id.setting_lock_title)!;
        lockSummary = FindViewById<TextView>(Resource.Id.setting_lock_summary)!;
        lockSwitch = FindViewById<Switch>(Resource.Id.setting_lock_switch)!;

        // The whole row toggles; the switch itself only shows the state.
        FindViewById(Resource.Id.setting_lock)!.Click += (_, _) =>
        {
            AppSettings.LockEnabled = !AppSettings.LockEnabled;
            UpdateSettings();
        };

        fullScreenTitle = FindViewById<TextView>(Resource.Id.setting_fullscreen_title)!;
        fullScreenSummary = FindViewById<TextView>(Resource.Id.setting_fullscreen_summary)!;
        fullScreenSwitch = FindViewById<Switch>(Resource.Id.setting_fullscreen_switch)!;
        FindViewById(Resource.Id.setting_fullscreen)!.Click += (_, _) =>
        {
            AppSettings.FullScreen = !AppSettings.FullScreen;
            ApplySystemBars();
            UpdateSettings();
        };
        ApplySystemBars();

        AdBlocker.Init(this); // starts parsing the lists in the background, ahead of the first page
        listSettings = new[]
        {
            SetUpListSetting(AdBlocker.Ads, () => AppSettings.AdBlockEnabled, on => AppSettings.AdBlockEnabled = on,
                Resource.Id.setting_adblock, Resource.Id.setting_adblock_title, Resource.Id.setting_adblock_summary,
                Resource.Id.setting_adblock_switch, Resource.Id.setting_adblock_list, Resource.Id.setting_adblock_update),
            SetUpListSetting(AdBlocker.Trackers, () => AppSettings.PrivacyBlockEnabled, on => AppSettings.PrivacyBlockEnabled = on,
                Resource.Id.setting_privacy, Resource.Id.setting_privacy_title, Resource.Id.setting_privacy_summary,
                Resource.Id.setting_privacy_switch, Resource.Id.setting_privacy_list, Resource.Id.setting_privacy_update),
            SetUpListSetting(AdBlocker.Cookies, () => AppSettings.CookieBlockEnabled, on => AppSettings.CookieBlockEnabled = on,
                Resource.Id.setting_cookies, Resource.Id.setting_cookies_title, Resource.Id.setting_cookies_summary,
                Resource.Id.setting_cookies_switch, Resource.Id.setting_cookies_list, Resource.Id.setting_cookies_update),
        };

        themeTitle = FindViewById<TextView>(Resource.Id.setting_theme_title)!;
        themeChoices = FindViewById(Resource.Id.setting_theme_choices)!;
        themeButtons = new[]
        {
            (AppTheme.System, FindViewById<TextView>(Resource.Id.setting_theme_system)!),
            (AppTheme.Light, FindViewById<TextView>(Resource.Id.setting_theme_light)!),
            (AppTheme.Dark, FindViewById<TextView>(Resource.Id.setting_theme_dark)!),
        };
        foreach (var (theme, button) in themeButtons)
        {
            button.Click += (_, _) =>
            {
                if (AppSettings.Theme == theme)
                    return;
                AppSettings.Theme = theme;
                ApplyTheme();
                ApplyColors();
            };
        }

        systemNight = Resources!.Configuration!.UiMode & UiMode.NightMask;
        ApplyTheme();
    }

    /// <summary>
    /// Puts the chosen theme into effect. Android 12+ keeps a per-app night mode and reports
    /// the switch through OnConfigurationChanged; below that we patch our own Resources'
    /// uiMode, which the colour lookups (and IsNight) then follow.
    /// </summary>
    void ApplyTheme()
    {
        var theme = AppSettings.Theme;
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            var mode = theme switch { AppTheme.Light => UiNightMode.No, AppTheme.Dark => UiNightMode.Yes, _ => UiNightMode.Auto };
            ((UiModeManager)GetSystemService(UiModeService)!).SetApplicationNightMode((int)mode);
            return;
        }

        var night = theme switch { AppTheme.Light => UiMode.NightNo, AppTheme.Dark => UiMode.NightYes, _ => systemNight };
        var config = new Configuration(Resources!.Configuration);
        if ((config.UiMode & UiMode.NightMask) == night)
            return;
        config.UiMode = (config.UiMode & ~UiMode.NightMask) | night;
#pragma warning disable CA1422 // the way to override resources in place below Android 12
        Resources.UpdateConfiguration(config, Resources.DisplayMetrics);
#pragma warning restore CA1422
    }

    /// <summary>A configuration change carries the phone's own light/dark state: put ours back over it.</summary>
    void OnSystemConfigurationChanged(Configuration newConfig)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
            return;
        systemNight = newConfig.UiMode & UiMode.NightMask;
        ApplyTheme();
    }

    void ShowSettings()
    {
        HideKeyboard();
        UpdateSettings();
        FindViewById(Resource.Id.settings_scroll)!.ScrollTo(0, 0);
        settingsScreen.Alpha = 0f;
        settingsScreen.Visibility = ViewStates.Visible;
        settingsScreen.Animate()!.Alpha(1f).SetDuration(120).Start();
    }

    void HideSettings()
    {
        if (!SettingsVisible)
            return;
        settingsScreen.Animate()!.Cancel();
        settingsScreen.Visibility = ViewStates.Gone;
    }

    void UpdateSettings()
    {
        lockSwitch.Checked = AppSettings.LockEnabled;
        fullScreenSwitch.Checked = AppSettings.FullScreen;
        // Without a screen lock there is nothing to check against, so the lock never shows.
        lockSummary.SetText(IsDeviceSecure() ? Resource.String.setting_lock_summary : Resource.String.setting_lock_no_screen_lock);
        foreach (var setting in listSettings)
        {
            setting.Toggle.Checked = setting.IsOn();
            UpdateListNote(setting);
        }
        UpdateThemeButtons();
    }

    /// <summary>A filter list's row (title, summary, switch) and the row beneath with its date and Update button.</summary>
    sealed class ListSetting
    {
        public required FilterList List;
        public required Func<bool> IsOn;
        public required TextView Title, Summary, Note, Update;
        public required Switch Toggle;
        public bool Updating;
        public string? Message; // the outcome of the last update, shown above the list's date
    }

    ListSetting SetUpListSetting(FilterList list, Func<bool> isOn, Action<bool> setOn,
        int rowId, int titleId, int summaryId, int switchId, int noteId, int updateId)
    {
        var setting = new ListSetting
        {
            List = list,
            IsOn = isOn,
            Title = FindViewById<TextView>(titleId)!,
            Summary = FindViewById<TextView>(summaryId)!,
            Toggle = FindViewById<Switch>(switchId)!,
            Note = FindViewById<TextView>(noteId)!,
            Update = FindViewById<TextView>(updateId)!,
        };
        setting.Note.MovementMethod = LinkMovementMethod.Instance; // for the reset link
        setting.Note.SetHighlightColor(Color.Transparent);
        // The whole row toggles; the switch itself only shows the state.
        FindViewById(rowId)!.Click += (_, _) =>
        {
            setOn(!isOn());
            list.SetEnabled(isOn());
            UpdateSettings();
        };
        setting.Update.Click += async (_, _) =>
        {
            if (setting.Updating)
                return;
            setting.Updating = true;
            setting.Message = null;
            UpdateListNote(setting);
            var result = await list.UpdateAsync(); // back on the UI thread after
            setting.Updating = false;
            setting.Message = result switch
            {
                FilterList.UpdateResult.UpToDate => GetString(Resource.String.setting_adblock_up_to_date),
                FilterList.UpdateResult.Failed => GetString(Resource.String.setting_adblock_update_failed),
                _ => null,
            };
            UpdateListNote(setting);
        };
        return setting;
    }

    void UpdateListNote(ListSetting setting)
    {
        var update = setting.Update;
        update.SetText(setting.Updating ? Resource.String.setting_adblock_updating : Resource.String.setting_adblock_update);
        update.Enabled = !setting.Updating;
        update.Alpha = setting.Updating ? 0.5f : 1f;

        var list = setting.List.CurrentList();
        string note;
        if (list.Downloaded && list.FetchedUtc is { } fetched)
        {
            var when = Android.Text.Format.DateUtils.FormatDateTime(this, new DateTimeOffset(fetched).ToUnixTimeMilliseconds(),
                Android.Text.Format.FormatStyleFlags.ShowDate | Android.Text.Format.FormatStyleFlags.ShowTime |
                Android.Text.Format.FormatStyleFlags.ShowYear | Android.Text.Format.FormatStyleFlags.AbbrevMonth);
            note = GetString(Resource.String.setting_adblock_fetched, new Java.Lang.String(when ?? ""));
        }
        else if (list.ListDateUtc is { } date)
        {
            var when = Android.Text.Format.DateUtils.FormatDateTime(this, new DateTimeOffset(date, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                Android.Text.Format.FormatStyleFlags.ShowDate | Android.Text.Format.FormatStyleFlags.ShowYear |
                Android.Text.Format.FormatStyleFlags.AbbrevMonth);
            note = GetString(Resource.String.setting_adblock_builtin, new Java.Lang.String(when ?? ""));
        }
        else
        {
            note = GetString(Resource.String.setting_adblock_builtin_undated);
        }
        var hits = setting.List.Hits;
        note += "\n" + Resources!.GetQuantityString(Resource.Plurals.setting_list_hits, (int)Math.Min(hits, int.MaxValue),
            new Java.Lang.String(hits.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)));
        var text = new SpannableStringBuilder(setting.Message is null ? note : setting.Message + "\n" + note);
        if (hits > 0)
        {
            // An inline "reset" link after the count.
            text.Append(" · ");
            var start = text.Length();
            text.Append(GetString(Resource.String.setting_list_hits_reset));
            text.SetSpan(new LinkSpan(new Color(GetColor(Resource.Color.accent)), () =>
            {
                setting.List.ResetHits();
                UpdateListNote(setting);
            }), start, text.Length(), SpanTypes.ExclusiveExclusive);
        }
        setting.Note.SetText(text, TextView.BufferType.Spannable);
    }

    /// <summary>A tappable run of text in a TextView, in the accent colour and underlined.</summary>
    sealed class LinkSpan(Color color, Action onClick) : ClickableSpan
    {
        public override void OnClick(View widget) => onClick();

        public override void UpdateDrawState(TextPaint ds)
        {
            ds.Color = color;
            ds.UnderlineText = true;
        }
    }

    void UpdateThemeButtons()
    {
        var foreground = new Color(GetColor(Resource.Color.chrome_foreground));
        var hint = new Color(GetColor(Resource.Color.chrome_hint));
        var accent = new Color(GetColor(Resource.Color.accent));
        var density = Resources!.DisplayMetrics!.Density;
        var radius = 22 * density;

        // A rounded track in the address-bar colour, with the chosen segment outlined.
        var track = new GradientDrawable();
        track.SetColor(GetColor(Resource.Color.address_background));
        track.SetCornerRadius(radius);
        themeChoices.Background = track;

        foreach (var (theme, button) in themeButtons)
        {
            var selected = AppSettings.Theme == theme;
            var pill = new GradientDrawable();
            pill.SetCornerRadius(radius);
            pill.SetColor(selected ? Color.Argb(60, accent.R, accent.G, accent.B) : Color.Transparent);
            if (selected)
                pill.SetStroke((int)Math.Round(1.5 * density), accent);
            button.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(40, hint.R, hint.G, hint.B)), pill, null);
            button.SetTextColor(selected ? foreground : hint);
            button.SetTypeface(null, selected ? TypefaceStyle.Bold : TypefaceStyle.Normal);
            button.Selected = selected;
        }
    }

    void ApplySettingsColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        var foreground = new Color(GetColor(Resource.Color.chrome_foreground));
        var hint = new Color(GetColor(Resource.Color.chrome_hint));
        var accent = new Color(GetColor(Resource.Color.accent));
        settingsScreen.SetBackgroundColor(chrome);
        settingsTitle.SetTextColor(hint);
        foreach (var header in settingsHeaders)
            header.SetTextColor(accent);
        lockTitle.SetTextColor(foreground);
        lockSummary.SetTextColor(hint);
        themeTitle.SetTextColor(foreground);
        fullScreenTitle.SetTextColor(foreground);
        fullScreenSummary.SetTextColor(hint);
        UpdateThemeButtons();

        int[][] states = { new[] { Android.Resource.Attribute.StateChecked }, Array.Empty<int>() };
        // Off: a thumb in the text colour on a faint track, so it reads in light and dark.
        var density = Resources!.DisplayMetrics!.Density;
        foreach (var setting in listSettings)
        {
            setting.Title.SetTextColor(foreground);
            setting.Summary.SetTextColor(hint);
            setting.Note.SetTextColor(hint);
            var pill = new GradientDrawable();
            pill.SetCornerRadius(20 * density);
            pill.SetStroke((int)Math.Round(1.5 * density), accent);
            setting.Update.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(60, accent.R, accent.G, accent.B)), pill, null);
            setting.Update.SetTextColor(foreground);
        }
        foreach (var toggle in listSettings.Select(s => s.Toggle).Prepend(lockSwitch).Prepend(fullScreenSwitch))
        {
            toggle.ThumbTintList = new ColorStateList(states, new int[] { accent, foreground });
            toggle.TrackTintList = new ColorStateList(states, new int[] { Color.Argb(110, accent.R, accent.G, accent.B), hint });
        }
    }
}
