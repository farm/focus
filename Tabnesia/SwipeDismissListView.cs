using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace Tabnesia;

/// <summary>
/// A ListView whose rows can be swiped left or right to dismiss them. While a row is
/// dragged it fades, and the space it uncovers fills with a coloured card carrying a
/// close icon that strengthens as the row nears the dismiss point. Taps, scrolling and
/// the rows' own buttons keep working: a swipe only starts once the finger has moved
/// clearly sideways.
/// </summary>
[Register("app.tabnesia.browser.SwipeDismissListView")]
public sealed class SwipeDismissListView : ListView
{
    const float DismissFraction = 0.35f; // of the list width

    /// <summary>Whether the row at this adapter position may be swiped away.</summary>
    public Func<int, bool>? CanSwipe { get; set; }

    /// <summary>Called with the adapter position once a row has been swiped off.</summary>
    public Action<int>? Dismissed { get; set; }

    int slop, minFling;
    float density;
    float downX, downY;
    int downPosition = -1;
    View? row;         // the row being dragged or settling
    bool swiping, settling;
    VelocityTracker? velocity;

    readonly Paint cardPaint = new(PaintFlags.AntiAlias);
    Drawable? icon;

    public SwipeDismissListView(Context context, IAttributeSet? attrs) : base(context, attrs) => Init(context);

    SwipeDismissListView(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer) => Init(Context!);

    void Init(Context context)
    {
        var config = ViewConfiguration.Get(context)!;
        slop = config.ScaledTouchSlop;
        minFling = config.ScaledMinimumFlingVelocity * 8;
        density = context.Resources!.DisplayMetrics!.Density;
        icon = context.GetDrawable(Resource.Drawable.ic_close)?.Mutate();
    }

    public void SetSwipeColors(Color card, Color iconColor)
    {
        cardPaint.Color = card;
        icon?.SetTint(iconColor);
        Invalidate();
    }

    public override bool OnInterceptTouchEvent(MotionEvent? ev) =>
        ev is not null && Track(ev) || base.OnInterceptTouchEvent(ev);

    public override bool OnTouchEvent(MotionEvent? ev) =>
        ev is not null && Track(ev) || base.OnTouchEvent(ev);

    /// <summary>Follows a gesture; returns true once it is a swipe, which this view then owns.</summary>
    bool Track(MotionEvent ev)
    {
        switch (ev.ActionMasked)
        {
            case MotionEventActions.Down:
                Reset();
                if (settling)
                    return false;
                downX = ev.GetX();
                downY = ev.GetY();
                downPosition = PointToPosition((int)downX, (int)downY);
                if (downPosition != InvalidPosition && CanSwipe?.Invoke(downPosition) == true)
                {
                    row = GetChildAt(downPosition - FirstVisiblePosition);
                    velocity = VelocityTracker.Obtain();
                    velocity!.AddMovement(ev);
                }
                return false;

            case MotionEventActions.Move:
            {
                if (row is null || settling)
                    return false;
                velocity?.AddMovement(ev);
                var dx = ev.GetX() - downX;
                var dy = ev.GetY() - downY;
                if (!swiping)
                {
                    if (Math.Abs(dy) > slop && Math.Abs(dy) > Math.Abs(dx))
                    {
                        Reset(); // a scroll, not a swipe
                        return false;
                    }
                    if (Math.Abs(dx) <= slop || Math.Abs(dx) < Math.Abs(dy) * 1.5f)
                        return false;
                    swiping = true;
                    Parent?.RequestDisallowInterceptTouchEvent(true);
                    CancelListTouch(ev); // no click, long-press or pressed state for this touch
                }
                Apply(row, dx);
                return true;
            }

            case MotionEventActions.Up:
            {
                if (!swiping || row is null)
                {
                    Reset();
                    return false;
                }
                velocity?.AddMovement(ev);
                velocity?.ComputeCurrentVelocity(1000);
                var vx = velocity?.XVelocity ?? 0;
                var dx = row.TranslationX;
                var flung = Math.Abs(vx) > minFling && Math.Sign(vx) == Math.Sign(dx) && Math.Abs(dx) > slop * 2;
                var dismiss = Math.Abs(dx) > Width * DismissFraction || flung;
                Settle(row, dismiss ? Math.Sign(dx) * Width : 0, dismiss, downPosition);
                swiping = false;
                RecycleVelocity();
                return true;
            }

            case MotionEventActions.Cancel:
            {
                var wasSwiping = swiping;
                if (wasSwiping && row is not null)
                    Settle(row, 0, false, downPosition);
                else
                    Reset();
                swiping = false;
                RecycleVelocity();
                return wasSwiping;
            }
        }
        return swiping;
    }

    void CancelListTouch(MotionEvent ev)
    {
        var cancel = MotionEvent.Obtain(ev)!;
        cancel.Action = MotionEventActions.Cancel;
        base.OnTouchEvent(cancel);
        cancel.Recycle();
    }

    float Progress(float dx) => Width == 0 ? 0 : Math.Min(1f, Math.Abs(dx) / (Width * DismissFraction));

    void Apply(View view, float dx)
    {
        view.TranslationX = dx;
        view.Alpha = 1f - 0.6f * Progress(dx);
        Invalidate(); // redraw the card behind the row
    }

    void Settle(View view, float target, bool dismiss, int position)
    {
        settling = true;
        var animator = ValueAnimator.OfFloat(view.TranslationX, target)!;
        animator.SetDuration(dismiss ? 160 : 200);
        animator.Update += (_, e) => Apply(view, ((Java.Lang.Float)e.Animation.AnimatedValue!).FloatValue());
        animator.AnimationEnd += (_, _) =>
        {
            // Rows are recycled: put this one back before the list rebinds it.
            view.TranslationX = 0;
            view.Alpha = 1;
            settling = false;
            row = null;
            Invalidate();
            if (dismiss)
                Dismissed?.Invoke(position);
        };
        animator.Start();
    }

    void Reset()
    {
        if (!settling)
            row = null;
        downPosition = InvalidPosition;
        swiping = false;
        RecycleVelocity();
    }

    void RecycleVelocity()
    {
        velocity?.Recycle();
        velocity = null;
    }

    protected override void DispatchDraw(Canvas canvas)
    {
        // The card goes in the strip the row has uncovered, under the rows themselves.
        if (row is { } view && view.TranslationX != 0)
        {
            var dx = view.TranslationX;
            float h = 8 * density, v = 2 * density, radius = 16 * density;
            float left = view.Left + h, right = view.Right - h;
            var card = dx > 0
                ? new RectF(left, view.Top + v, Math.Min(right, left + dx), view.Bottom - v)
                : new RectF(Math.Max(left, right + dx), view.Top + v, right, view.Bottom - v);
            var progress = Progress(dx);
            cardPaint.Alpha = (int)(255 * (0.45f + 0.55f * progress));
            canvas.DrawRoundRect(card, radius, radius, cardPaint);

            if (icon is not null)
            {
                var size = (int)(24 * density);
                var margin = (int)(20 * density);
                var top = (int)(card.CenterY() - size / 2f);
                var x = dx > 0 ? (int)left + margin : (int)right - margin - size;
                // Only once the strip is wide enough to hold it.
                if (card.Width() > margin + size)
                {
                    icon.SetBounds(x, top, x + size, top + size);
                    icon.Alpha = (int)(255 * progress);
                    icon.Draw(canvas);
                }
            }
        }
        base.DispatchDraw(canvas);
    }
}
