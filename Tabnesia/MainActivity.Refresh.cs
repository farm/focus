using Android.Animation;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;

namespace Tabnesia;

// Pull-to-refresh: drag a page down past its top and a refresh icon slides in, turning as it
// comes. Once it is all the way out (it changes colour, with a tick of haptics), letting go
// reloads the page; letting go earlier puts it away.
public partial class MainActivity
{
    /// <summary>How far to pull (dp) for a release to reload.</summary>
    const float RefreshTriggerDp = 80;
    /// <summary>The icon stops following the finger here (dp).</summary>
    const float RefreshMaxDp = 120;

    /// <summary>
    /// In full screen, a swipe from the top edge is for peeking at the status bar, so it must not
    /// refresh the page: not from the status bar's strip, nor just below it (a finger isn't precise).
    /// </summary>
    float ITabHost.PullsStartBelow => AppSettings.FullScreen ? statusBarHeight + Dp(16) : 0;
    float statusBarHeight;

    ImageView refreshIndicator = null!;
    BrowserTab? refreshingTab;
    bool refreshArmed, refreshSawLoading;
    ObjectAnimator? refreshSpin;

    float Dp(float dp) => dp * Resources!.DisplayMetrics!.Density;

    void SetUpRefresh()
    {
        statusBarHeight = Dp(24); // until the window's insets say better (Android 11+)
        refreshIndicator = FindViewById<ImageView>(Resource.Id.refresh_indicator)!;
    }

    void ITabHost.OnPull(BrowserTab tab, float distance)
    {
        if (tab != Current || refreshingTab is not null)
            return;
        var trigger = Dp(RefreshTriggerDp);
        var progress = Math.Min(distance / trigger, 1f);
        var armed = distance >= trigger;

        refreshIndicator.Animate()!.Cancel();
        refreshIndicator.Visibility = ViewStates.Visible;
        refreshIndicator.TranslationY = Math.Min(distance, Dp(RefreshMaxDp)) - refreshIndicator.Height - Dp(4);
        refreshIndicator.Alpha = 0.3f + 0.7f * progress;
        refreshIndicator.ScaleX = refreshIndicator.ScaleY = 0.6f + 0.4f * progress;
        refreshIndicator.Rotation = distance / trigger * 270f;
        if (armed != refreshArmed)
        {
            refreshArmed = armed;
            TintRefresh();
            if (armed)
                refreshIndicator.PerformHapticFeedback(FeedbackConstants.ContextClick);
        }
    }

    void ITabHost.OnPullReleased(BrowserTab tab, float distance)
    {
        if (tab != Current || refreshingTab is not null)
            return;
        if (distance < Dp(RefreshTriggerDp))
        {
            HideRefresh();
            return;
        }

        // Reload, and keep the icon spinning where it is until the page has loaded again.
        refreshingTab = tab;
        refreshSawLoading = false;
        refreshIndicator.Animate()!.TranslationY(Dp(RefreshTriggerDp) - refreshIndicator.Height - Dp(4))
            .ScaleX(1f).ScaleY(1f).Alpha(1f).SetDuration(150).Start();
        refreshSpin = ObjectAnimator.OfFloat(refreshIndicator, "rotation", refreshIndicator.Rotation, refreshIndicator.Rotation + 360f)!;
        refreshSpin.SetDuration(800);
        refreshSpin.RepeatCount = ValueAnimator.Infinite;
        refreshSpin.SetInterpolator(new LinearInterpolator());
        refreshSpin.Start();
        tab.View.Reload();
        // In case the page never reports loading (or never finishes), don't spin forever.
        refreshIndicator.PostDelayed(() => { if (refreshingTab == tab) EndRefresh(); }, 15_000);
    }

    /// <summary>Called on every progress change: the spinner goes once the reload has run its course.</summary>
    void UpdateRefresh()
    {
        if (refreshingTab is null)
            return;
        if (refreshingTab != Current)
        {
            EndRefresh();
            return;
        }
        if (refreshingTab.Progress < 100)
            refreshSawLoading = true;
        else if (refreshSawLoading)
            EndRefresh();
    }

    void EndRefresh()
    {
        refreshingTab = null;
        HideRefresh();
    }

    void HideRefresh()
    {
        refreshSpin?.Cancel();
        refreshSpin = null;
        refreshArmed = false;
        if (refreshIndicator.Visibility != ViewStates.Visible)
            return;
        refreshIndicator.Animate()!.Cancel();
        refreshIndicator.Animate()!.TranslationY(-refreshIndicator.Height - Dp(4)).Alpha(0f).ScaleX(0.6f).ScaleY(0.6f)
            .SetDuration(180)
            .WithEndAction(new Java.Lang.Runnable(() =>
            {
                refreshIndicator.Visibility = ViewStates.Gone;
                TintRefresh();
            }))!
            .Start();
    }

    void TintRefresh()
    {
        var color = refreshArmed || refreshingTab is not null ? Resource.Color.accent : Resource.Color.chrome_foreground;
        refreshIndicator.ImageTintList = ColorStateList.ValueOf(new Color(GetColor(color)));
    }

    void ApplyRefreshColors()
    {
        var circle = new GradientDrawable();
        circle.SetShape(ShapeType.Oval);
        circle.SetColor(GetColor(Resource.Color.address_background));
        refreshIndicator.Background = circle;
        TintRefresh();
    }
}
