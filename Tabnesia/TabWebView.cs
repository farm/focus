using Android.Content;
using Android.Runtime;
using Android.Views;
using Android.Webkit;

namespace Tabnesia;

/// <summary>
/// A WebView that reports pulls past the top of the page, for pull-to-refresh. A pull starts
/// only when the page itself has hit its top while the finger drags down (WebView reports that
/// as an overscroll of the page), so dragging inside a scrolled box, a map or a carousel never
/// starts one; nor does a swipe from the top edge that is for the status bar. From then on the gesture is ours: the page gets a cancel and no more moves.
/// </summary>
sealed class TabWebView : WebView
{
    /// <summary>Drag distance per pixel pulled: a little resistance, like the system's.</summary>
    const float Resistance = 0.55f;

    /// <summary>How far the page is pulled past its top (px, 0 or more), while pulling.</summary>
    public Action<float>? Pulled;

    /// <summary>The pull ended: how far it got (px; 0 when abandoned or cancelled).</summary>
    public Action<float>? Released;

    /// <summary>A drag that starts above this (px from the view's top) never pulls.</summary>
    public Func<float>? PullsStartBelow;

    bool touching, atTop, pulling, mayPull;
    float lastY, movedBy, anchorY;

    public TabWebView(Context context) : base(context) { }

    public TabWebView(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer) { }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
            return base.OnTouchEvent(e);

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                touching = true;
                atTop = pulling = false;
                mayPull = e.GetY() >= (PullsStartBelow?.Invoke() ?? 0);
                lastY = e.GetY();
                movedBy = 0;
                break;
            case MotionEventActions.Move:
                movedBy = e.GetY() - lastY;
                lastY = e.GetY();
                if (pulling)
                {
                    Pulled?.Invoke(Distance(e));
                    return true;
                }
                break;
            case MotionEventActions.PointerDown when pulling:
                return true; // a second finger doesn't turn a pull into a pinch
            case MotionEventActions.Up or MotionEventActions.Cancel:
                touching = false;
                if (pulling)
                {
                    pulling = false;
                    Released?.Invoke(e.ActionMasked == MotionEventActions.Up ? Distance(e) : 0);
                    return true;
                }
                break;
        }

        var handled = base.OnTouchEvent(e);
        if (atTop && !pulling && e.ActionMasked == MotionEventActions.Move && e.PointerCount == 1)
        {
            // The page can't go further up: take over, and tell the page its gesture ended.
            pulling = true;
            anchorY = e.GetY();
            var cancel = MotionEvent.Obtain(e)!;
            cancel.Action = MotionEventActions.Cancel;
            base.OnTouchEvent(cancel);
            cancel.Recycle();
            Pulled?.Invoke(0);
        }
        return handled;
    }

    float Distance(MotionEvent e) => Math.Max(0, (e.GetY() - anchorY) * Resistance);

    protected override void OnOverScrolled(int scrollX, int scrollY, bool clampedX, bool clampedY)
    {
        base.OnOverScrolled(scrollX, scrollY, clampedX, clampedY);
        // Clamped at the top while the finger moves down: the page wants to go past its top.
        if (touching && mayPull && clampedY && scrollY == 0 && movedBy > 0)
            atTop = true;
    }
}
