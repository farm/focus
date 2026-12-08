using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Hardware.Biometrics;
using Android.Views;
using Android.Widget;

namespace Vanish;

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
    }

    /// <summary>Covers the app at once; the prompt follows when the app is in front.</summary>
    void Lock()
    {
        if (!HasTabsToHide || !IsDeviceSecure() || AppLock.DisabledForDebugging(this))
            return; // nothing to hide, no fingerprint/PIN to check against, or a test run
        locked = true;
        // Each time the app comes back, ask once more, unless the app was only hidden by
        // the PIN screen it opened itself (asking again after a cancel there would loop).
        if (!authenticating)
            promptOnResume = true;
        HideKeyboard();
        HideHistory();
        lockText.SetText(Resource.String.lock_text);
        lockScreen.Visibility = ViewStates.Visible;
        lockScreen.RequestFocus(); // keys must not reach the hidden address bar or page
    }

    void Unlock()
    {
        locked = false;
        authenticating = false;
        lockScreen.Visibility = ViewStates.Gone;
        Current?.View.OnResume();
        Current?.View.ResumeTimers();
        if (Current is { } tab && IsUnused(tab) && !TabScreenVisible)
            ShowKeyboard(); // a fresh tab is waiting for an address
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
            Android.Util.Log.Warn("Vanish", $"Biometric prompt failed: {ex.Message}");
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
            Android.Util.Log.Info("Vanish", "Unlock: authenticated");
            activity.Unlock();
        }

        // Cancelled, too many attempts, etc.: stay locked; the Unlock button tries again.
        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
        {
            Android.Util.Log.Info("Vanish", $"Unlock: prompt ended ({errorCode})");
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

/// <summary>
/// The developer switch for the app lock, so scripted test runs don't need a fingerprint.
/// Debug builds only, and only settable over adb (run-as works only on debuggable builds):
///   adb shell run-as app.vanish.browser touch files/no_lock    (lock off)
///   adb shell run-as app.vanish.browser rm files/no_lock       (lock on)
/// Release builds ignore the file.
/// </summary>
static class AppLock
{
    public const string DebugSwitchFile = "no_lock";

#if DEBUG
    public static bool DisabledForDebugging(Context context) =>
        File.Exists(System.IO.Path.Combine(context.FilesDir!.AbsolutePath, DebugSwitchFile));
#else
    public static bool DisabledForDebugging(Context context) => false;
#endif
}
