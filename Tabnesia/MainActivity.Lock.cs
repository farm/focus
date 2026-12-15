using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Hardware.Biometrics;
using Android.Views;
using Android.Widget;

namespace Tabnesia;

// App lock: whenever there are tabs to hide (kept tabs at launch, or any used tab when the
// app comes back from the background), a cover hides everything until the user passes the
// fingerprint prompt (or the device PIN/pattern/password as the fallback). A launch with
// nothing open skips it: there is nothing to hide.
public partial class MainActivity
{
    const int UnlockRequest = 1002;

    View lockScreen = null!;
    TextView lockText = null!;
    TextView lockButton = null!;

    bool locked;
    bool promptOnResume;   // ask once each time the app is locked, not again after a cancel
    bool authenticating;
    bool leavingForChooser; // our own file picker is not "leaving the app"

    bool HasTabsToHide => tabs.Any(t => !IsUnused(t)) || closed is not null;

    void SetUpLock()
    {
        lockScreen = FindViewById(Resource.Id.lock_screen)!;
        lockText = FindViewById<TextView>(Resource.Id.lock_text)!;
        lockButton = FindViewById<TextView>(Resource.Id.lock_button)!;
        lockButton.Click += (_, _) => Authenticate();
        // The cover takes focus only to keep keys from the page: no grey focus highlight over it.
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            lockScreen.DefaultFocusHighlightEnabled = false;
        lockScreen.LayoutChange += (_, _) => PlaceLockButton();
        FindViewById(Resource.Id.lock_message)!.LayoutChange += (_, _) => PlaceLockButton(); // e.g. an error text
    }

    // Where an in-display fingerprint sensor sits: its centre, up from the screen's bottom edge
    // (measured from the system's own sensor bounds: 230 px of 2400 at 420 dpi, density 375).
    const int SensorFromBottomDp = 98;

    /// <summary>
    /// Puts the Unlock button where the finger goes for the fingerprint prompt, so the same
    /// touch that reopens the prompt is already on the sensor. Measured in screen coordinates,
    /// as the cover's own bottom moves with the navigation bar (and fullscreen video).
    /// </summary>
    void PlaceLockButton()
    {
        var message = FindViewById(Resource.Id.lock_message)!;
        float density = Resources!.DisplayMetrics!.Density;
        int Dp(float v) => (int)(v * density);
        if (lockButton.Height == 0)
            return;
        var at = new int[2];
        lockScreen.GetLocationOnScreen(at);
        int screenBottom = lockScreen.RootView!.Height; // edge to edge: the window is the screen
        int centre = screenBottom - Dp(SensorFromBottomDp) - at[1]; // in the cover's coordinates
        int top = centre - lockButton.Height / 2;
        // Never over the message, nor off the cover (landscape, small windows).
        top = Math.Max(top, message.Bottom + Dp(24));
        top = Math.Min(top, lockScreen.Height - lockButton.Height);
        lockButton.TranslationY = top - lockButton.Top;
    }

    /// <summary>Covers the app at once; the prompt follows when the app is in front.</summary>
    void Lock()
    {
        if (!AppSettings.LockEnabled || !HasTabsToHide || !IsDeviceSecure() || AppEnvironment.IsTestSession)
            return; // turned off, nothing to hide, no fingerprint/PIN to check against, or a test run
        locked = true;
        // Each time the app comes back, ask once more, unless the app was only hidden by
        // the PIN screen it opened itself (asking again after a cancel there would loop).
        if (!authenticating)
            promptOnResume = true;
        HideKeyboard();
        HideHistory();
        lockText.SetText(Resource.String.lock_text);
        lockScreen.Visibility = ViewStates.Visible;
        HideBehindLock(true);
        lockScreen.RequestFocus(); // keys must not reach the hidden address bar or page
    }

    /// <summary>What each view under the cover had before the lock: accessibility, visibility.</summary>
    readonly List<(View View, ImportantForAccessibility Important, ViewStates Visibility)> hiddenByLock = new();

    /// <summary>
    /// The cover only hides the app from the eye: the page, its address and the tab list would
    /// stay in the accessibility tree, where screen readers and any app with accessibility
    /// access could read them. Marking them unimportant isn't enough (a service can ask for
    /// unimportant views too), so while locked everything but the cover is also invisible.
    /// </summary>
    void HideBehindLock(bool hide)
    {
        if (!hide)
        {
            foreach (var (view, important, visibility) in hiddenByLock)
            {
                view.ImportantForAccessibility = important;
                if (view.Visibility == ViewStates.Invisible)
                    view.Visibility = visibility; // unless something else changed it meanwhile
            }
            hiddenByLock.Clear();
            return;
        }
        if (hiddenByLock.Count > 0 || lockScreen.Parent is not ViewGroup root)
            return; // already hidden
        var under = Enumerable.Range(0, root.ChildCount).Select(i => root.GetChildAt(i)).OfType<View>()
            .Where(child => child != lockScreen)
            .Append(fullscreenView); // fullscreen video sits on the window's decor view, above the cover
        foreach (var view in under.OfType<View>())
        {
            hiddenByLock.Add((view, view.ImportantForAccessibility, view.Visibility));
            view.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
            if (view.Visibility == ViewStates.Visible)
                view.Visibility = ViewStates.Invisible;
        }
    }

    void Unlock()
    {
        locked = false;
        authenticating = false;
        lockScreen.Visibility = ViewStates.Gone;
        HideBehindLock(false);
        Current?.View.OnResume();
        Current?.View.ResumeTimers();
        // A fresh tab is waiting for an address, unless the browser is behind one of its own
        // full-screen pages (the tab list, Settings, History), where the keyboard has no place.
        if (Current is { } tab && IsUnused(tab) && !TabScreenVisible && !SettingsVisible && !HistoryVisible)
            ShowKeyboard();
        else
            webContainer.RequestFocus();
    }

    protected override void OnStop()
    {
        base.OnStop();
        if (!IsFinishing && !leavingForChooser)
            Lock(); // also covers the Recents thumbnail and the screen-off case
    }

    /// <summary>Called from OnResume: true while the app is locked (the page must stay paused).</summary>
    bool ResumeLocked()
    {
        if (!locked)
            return false;
        if (promptOnResume && !authenticating)
        {
            promptOnResume = false;
            // After the window is up, so the prompt has something to sit on.
            lockScreen.Post(Authenticate);
        }
        return true;
    }

    bool IsDeviceSecure() =>
        (GetSystemService(KeyguardService) as KeyguardManager)?.IsDeviceSecure == true;

    void Authenticate()
    {
        if (!locked || authenticating)
            return;
        if (!IsDeviceSecure())
        {
            Unlock(); // the lock screen was turned off meanwhile: nothing to check against
            return;
        }
        authenticating = true;
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            ShowBiometricPrompt();
        else
            ShowDeviceCredential();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    void ShowBiometricPrompt()
    {
        var builder = new BiometricPrompt.Builder(this).SetTitle(GetString(Resource.String.unlock_title))!;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            builder.SetAllowedAuthenticators(
                (int)(BiometricManagerAuthenticators.BiometricWeak | BiometricManagerAuthenticators.DeviceCredential));
        }
        else if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
#pragma warning disable CA1422 // the API 29 way to offer the PIN fallback
            builder.SetDeviceCredentialAllowed(true);
#pragma warning restore CA1422
        }
        else
        {
            builder.SetNegativeButton(GetString(Resource.String.cancel), MainExecutor!,
                new DialogClick(() => { authenticating = false; }));
        }

        try
        {
            builder.Build().Authenticate(new Android.OS.CancellationSignal(), MainExecutor!, new UnlockCallback(this));
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Tabnesia", $"Biometric prompt failed: {ex.Message}");
            authenticating = false;
            ShowDeviceCredential();
        }
    }

    /// <summary>Android 7–8 (and a fallback): the system's own PIN/pattern/password screen.</summary>
    void ShowDeviceCredential()
    {
        authenticating = true;
#pragma warning disable CA1422 // still the way below API 28
        var intent = (GetSystemService(KeyguardService) as KeyguardManager)?
            .CreateConfirmDeviceCredentialIntent(GetString(Resource.String.unlock_title), null);
#pragma warning restore CA1422
        if (intent is null)
        {
            Unlock(); // no credential set up
            return;
        }
        StartActivityForResult(intent, UnlockRequest);
    }

    /// <summary>OnActivityResult for the PIN screen; false if the result is someone else's.</summary>
    bool HandleUnlockResult(int requestCode, Result resultCode)
    {
        if (requestCode != UnlockRequest)
            return false;
        authenticating = false;
        if (resultCode == Result.Ok)
            Unlock();
        return true;
    }

    void ApplyLockColors()
    {
        var chrome = new Color(GetColor(Resource.Color.chrome_background));
        var onChrome = new Color(GetColor(Resource.Color.chrome_foreground));
        lockScreen.SetBackgroundColor(chrome);
        FindViewById<ImageView>(Resource.Id.lock_logo)!.ImageTintList = ColorStateList.ValueOf(onChrome);
        lockText.SetTextColor(new Color(GetColor(Resource.Color.chrome_hint)));
        lockButton.SetTextColor(onChrome);
        var pill = new GradientDrawable();
        pill.SetColor(GetColor(Resource.Color.address_background));
        pill.SetCornerRadius(24 * Resources!.DisplayMetrics!.Density);
        lockButton.Background = new RippleDrawable(ColorStateList.ValueOf(new Color(GetColor(Resource.Color.chrome_hint))), pill, null);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    sealed class UnlockCallback : BiometricPrompt.AuthenticationCallback
    {
        readonly MainActivity activity;

        public UnlockCallback(MainActivity activity) => this.activity = activity;

        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result)
        {
            Android.Util.Log.Info("Tabnesia", "Unlock: authenticated");
            activity.Unlock();
        }

        // Cancelled, too many attempts, etc.: stay locked; the Unlock button tries again.
        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
        {
            Android.Util.Log.Info("Tabnesia", $"Unlock: prompt ended ({errorCode})");
            activity.authenticating = false;
            if (errorCode is not (BiometricErrorCode.Canceled or BiometricErrorCode.UserCanceled) &&
                errString is not null)
                activity.lockText.Text = errString.ToString();
        }
    }

    sealed class DialogClick : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        readonly Action action;
        public DialogClick(Action action) => this.action = action;
        public void OnClick(IDialogInterface? dialog, int which) => action();
    }
}
