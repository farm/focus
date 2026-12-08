using Android.Content.Res;
using Android.Graphics;
using Android.Views;
using Android.Widget;

namespace Vanish;

// The Settings page, opened from the bottom of the "..." menu.
public partial class MainActivity
{
    View settingsScreen = null!;
    TextView settingsTitle = null!;
    TextView lockTitle = null!;
    TextView lockSummary = null!;
    Switch lockSwitch = null!;

    bool SettingsVisible => settingsScreen.Visibility == ViewStates.Visible;

    void SetUpSettings()
    {
        AppSettings.Load(this);
        settingsScreen = FindViewById(Resource.Id.settings_screen)!;
        settingsTitle = FindViewById<TextView>(Resource.Id.settings_title)!;
        lockTitle = FindViewById<TextView>(Resource.Id.setting_lock_title)!;
        lockSummary = FindViewById<TextView>(Resource.Id.setting_lock_summary)!;
        lockSwitch = FindViewById<Switch>(Resource.Id.setting_lock_switch)!;

        // The whole row toggles; the switch itself only shows the state.
        FindViewById(Resource.Id.setting_lock)!.Click += (_, _) =>
        {
            AppSettings.LockEnabled = !AppSettings.LockEnabled;
            UpdateSettings();
        };
    }

    void ShowSettings()
    {
        HideKeyboard();
        UpdateSettings();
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
        // Without a screen lock there is nothing to check against, so the lock never shows.
        lockSummary.SetText(IsDeviceSecure() ? Resource.String.setting_lock_summary : Resource.String.setting_lock_no_screen_lock);
    }

    void ApplySettingsColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        var foreground = new Color(GetColor(Resource.Color.chrome_foreground));
        var hint = new Color(GetColor(Resource.Color.chrome_hint));
        var accent = new Color(GetColor(Resource.Color.accent));
        settingsScreen.SetBackgroundColor(chrome);
        settingsTitle.SetTextColor(hint);
        lockTitle.SetTextColor(foreground);
        lockSummary.SetTextColor(hint);

        int[][] states = { new[] { Android.Resource.Attribute.StateChecked }, Array.Empty<int>() };
        // Off: a thumb in the text colour on a faint track, so it reads in light and dark.
        lockSwitch.ThumbTintList = new ColorStateList(states, new int[] { accent, foreground });
        lockSwitch.TrackTintList = new ColorStateList(states, new int[] { Color.Argb(110, accent.R, accent.G, accent.B), hint });
    }
}
