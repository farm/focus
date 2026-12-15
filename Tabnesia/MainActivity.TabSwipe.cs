using Android.Animation;
using Android.Graphics;
using Android.Views;
using Android.Views.Animations;
using Android.Views.InputMethods;
using Android.Widget;

namespace Tabnesia;

/// <summary>
/// The address bar, while not being edited, takes every touch itself: a tap on the favicon keeps
/// the tab or stops keeping it, any other tap (or a long press)
/// starts editing, and a sideways drag switches tabs like swiping between photos: the page
/// follows the finger, with the neighbouring tab sliding in beside it. A tab not on screen
/// shows as the snapshot taken when it was last left, or, before it has one, as a card with
/// its favicon and title.
/// </summary>
public partial class MainActivity
{
    /// <summary>Snapshots kept at most (the tabs left most recently); each is about 2-3 MB.</summary>
    const int MaxSnapshots = 8;
    /// <summary>Dragged past this share of the width, letting go switches tabs.</summary>
    const float SwitchFraction = 0.33f;
    /// <summary>How far the page follows the finger when there is no tab that way.</summary>
    const float EdgeResistance = 0.25f;

    View webFrame = null!;
    TabPeek prevPeek = null!, nextPeek = null!;
    readonly List<BrowserTab> snapshotOrder = new();

    // The gesture in progress.
    float downX, downY, dragX;
    bool dragging, moved, longPressed, onIcon;
    VelocityTracker? velocity;
    Java.Lang.Runnable? longPress;
    ValueAnimator? settle;

    void SetUpTabSwipe()
    {
        webFrame = FindViewById(Resource.Id.web_frame)!;
        var frame = (FrameLayout)webFrame;
        prevPeek = new TabPeek(this);
        nextPeek = new TabPeek(this);
        // Above the page, below the dim layer.
        frame.AddView(prevPeek.View, 1, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        frame.AddView(nextPeek.View, 2, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var slop = ViewConfiguration.Get(this)!.ScaledTouchSlop;
        var minFling = ViewConfiguration.Get(this)!.ScaledMinimumFlingVelocity * 4;
        address.Touch += (_, e) =>
        {
            if (address.HasFocus || settle is { IsRunning: true })
            {
                e.Handled = !address.HasFocus; // editing: the field gets its own touches; settling: nobody does
                return;
            }
            e.Handled = true;
            var ev = e.Event!;
            switch (ev.ActionMasked)
            {
                case MotionEventActions.Down:
                    downX = ev.RawX;
                    downY = ev.RawY;
                    dragging = moved = longPressed = false;
                    // The favicon, left of the text: a tap there keeps the tab or stops keeping it.
                    onIcon = ev.GetX() < address.PaddingStart && Current is { Url.Length: > 0 };
                    velocity?.Recycle();
                    velocity = VelocityTracker.Obtain();
                    velocity!.AddMovement(ev);
                    address.Pressed = true;
                    longPress = new Java.Lang.Runnable(() =>
                    {
                        if (dragging || moved)
                            return;
                        longPressed = true;
                        address.PerformHapticFeedback(FeedbackConstants.LongPress);
                        StartEditing();
                    });
                    address.PostDelayed(longPress, ViewConfiguration.LongPressTimeout);
                    break;

                case MotionEventActions.Move:
                    velocity?.AddMovement(ev);
                    var dx = ev.RawX - downX;
                    var dy = ev.RawY - downY;
                    if (!dragging && !moved && (Math.Abs(dx) > slop || Math.Abs(dy) > slop))
                    {
                        moved = true;
                        CancelLongPress();
                        address.Pressed = false;
                        if (Math.Abs(dx) > Math.Abs(dy))
                        {
                            dragging = true;
                            downX = ev.RawX; // follow from here, so the page doesn't jump by the slop
                            BeginDrag();
                        }
                    }
                    if (dragging)
                        DragTo(ev.RawX - downX);
                    break;

                case MotionEventActions.Up:
                    velocity?.AddMovement(ev);
                    CancelLongPress();
                    address.Pressed = false;
                    if (dragging)
                    {
                        velocity!.ComputeCurrentVelocity(1000);
                        EndDrag(velocity.XVelocity, minFling);
                    }
                    else if (!moved && !longPressed)
                    {
                        address.PlaySoundEffect(SoundEffects.Click);
                        if (onIcon && Current is { } tab)
                            TogglePin(tab);
                        else
                            StartEditing();
                    }
                    ReleaseVelocity();
                    break;

                case MotionEventActions.Cancel:
                    CancelLongPress();
                    address.Pressed = false;
                    if (dragging)
                        EndDrag(0, float.MaxValue);
                    ReleaseVelocity();
                    break;
            }
        };
    }

    void CancelLongPress()
    {
        if (longPress is not null)
            address.RemoveCallbacks(longPress);
        longPress = null;
    }

    void ReleaseVelocity()
    {
        velocity?.Recycle();
        velocity = null;
    }

    /// <summary>A tap on the bar: edit the address, all of it selected, keyboard up.</summary>
    void StartEditing()
    {
        if (locked)
            return;
        address.RequestFocus();
        address.SelectAll();
        var imm = (InputMethodManager?)GetSystemService(InputMethodService);
        imm?.ShowSoftInput(address, ShowFlags.Implicit);
    }

    BrowserTab? Neighbour(int direction) =>
        current + direction is var i && i >= 0 && i < tabs.Count ? tabs[i] : null;

    void BeginDrag()
    {
        settle?.Cancel();
        if (Current is { } shown)
            TakeSnapshot(shown); // the frame still shows it in place: once moved, it won't
        prevPeek.Show(Neighbour(-1));
        nextPeek.Show(Neighbour(1));
    }

    /// <summary>Moves the page (and the tab beside it) with the finger, <paramref name="dx"/> from where the drag began.</summary>
    void DragTo(float dx)
    {
        var width = webFrame.Width;
        if (width == 0)
            return;
        var direction = dx < 0 ? 1 : -1; // finger right-to-left: the next tab
        if (Neighbour(direction) is null)
            dx *= EdgeResistance;
        dragX = Math.Clamp(dx, -width, width);
        Place(dragX);
    }

    void Place(float x)
    {
        var width = webFrame.Width;
        webContainer.TranslationX = x;
        prevPeek.View.TranslationX = x - width;
        nextPeek.View.TranslationX = x + width;

        // The address follows: fade out the current one, fade in the neighbour's past halfway.
        var progress = width == 0 ? 0 : Math.Abs(x) / width;
        var neighbour = Neighbour(x < 0 ? 1 : -1);
        if (neighbour is null || progress < 0.02f)
        {
            address.Alpha = addressIcon.Alpha = 1f;
            address.Text = Current?.Url ?? "";
            ShowAddressIcon(Current);
            return;
        }
        address.Text = progress < 0.5f ? Current?.Url ?? "" : neighbour.Url;
        address.Alpha = Math.Abs(1f - 2f * progress);
        ShowAddressIcon(progress < 0.5f ? Current : neighbour);
        addressIcon.Alpha = address.Alpha;
    }

    void EndDrag(float velocityX, float minFling)
    {
        dragging = false;
        var width = webFrame.Width;
        var direction = dragX < 0 ? 1 : -1;
        var flung = Math.Abs(velocityX) >= minFling && Math.Sign(velocityX) == -direction;
        var commit = Neighbour(direction) is not null && width > 0 &&
                     (Math.Abs(dragX) > width * SwitchFraction || flung);
        var target = commit ? -direction * width : 0f;
#if DEBUG
        Android.Util.Log.Debug("Tabnesia", $"Swipe ended at {dragX:0} of {width}, velocity {velocityX:0} (fling {minFling:0}): " +
            (commit ? $"to tab {current + direction}" : "back"));
#endif

        var remaining = width == 0 ? 0 : Math.Abs(target - dragX) / width;
        settle = ValueAnimator.OfFloat(dragX, target)!;
        settle.SetDuration((long)Math.Max(90, 260 * remaining));
        settle.SetInterpolator(new DecelerateInterpolator(1.5f));
        settle.Update += (_, a) => Place((float)a.Animation.AnimatedValue!);
        settle.AnimationEnd += (_, _) =>
        {
            settle = null;
            if (commit)
                FinishSwitch(current + direction, direction);
            else
                ResetSwipe();
        };
        settle.Start();
    }

    /// <summary>
    /// The neighbour's snapshot now fills the frame: put the real tab in behind it, and fade the
    /// snapshot out once the page has had a moment to draw.
    /// </summary>
    void FinishSwitch(int index, int direction)
    {
        var peek = direction > 0 ? nextPeek : prevPeek;
        var other = direction > 0 ? prevPeek : nextPeek;
        other.Hide();
        ShowTab(index);
        webContainer.TranslationX = 0;
        address.Alpha = addressIcon.Alpha = 1f;
        peek.View.TranslationX = 0;
        peek.View.Animate()!.Alpha(0f).SetStartDelay(120).SetDuration(120)
            .WithEndAction(new Java.Lang.Runnable(peek.Hide))!.Start();
    }

    void ResetSwipe()
    {
        webContainer.TranslationX = 0;
        prevPeek.Hide();
        nextPeek.Hide();
        address.Alpha = addressIcon.Alpha = 1f;
        UpdateAddressText();
    }

    /// <summary>The current tab's page is what the window shows: nothing over it, not moved.</summary>
    bool PageOnScreen =>
        !locked && !TabScreenVisible && !SettingsVisible && !HistoryVisible &&
        webDim.Visibility != ViewStates.Visible && webContainer.TranslationX == 0;

    /// <summary>
    /// Keeps how the current tab <paramref name="tab"/> looks now, for when it is swiped back into
    /// view: a half-size copy of what the window shows of it (a WebView draws nothing into a
    /// software canvas), so only while nothing covers the page. Asynchronous; UI thread.
    /// </summary>
    void TakeSnapshot(BrowserTab tab)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26) || tab != Current || tab.IsDestroyed || !PageOnScreen)
            return;
        var width = webContainer.Width;
        var height = webContainer.Height;
        if (width == 0 || height == 0 || Window is not { } window)
            return;
        var at = new int[2];
        webContainer.GetLocationInWindow(at);
        var source = new Rect(at[0], at[1], at[0] + width, at[1] + height);
        try
        {
            var bitmap = Bitmap.CreateBitmap(width / 2, height / 2, Bitmap.Config.Argb8888!)!;
            PixelCopy.Request(window, source, bitmap, new CopyDone(result =>
            {
                if (result != PixelCopyResult.Success || tab.IsDestroyed)
                    return;
                tab.Snapshot = bitmap;
                snapshotOrder.Remove(tab);
                snapshotOrder.Add(tab);
                while (snapshotOrder.Count > MaxSnapshots)
                {
                    var oldest = snapshotOrder[0];
                    snapshotOrder.RemoveAt(0);
                    oldest.Snapshot = null; // left to the GC: a peek may still be drawing it
                }
            }), new Android.OS.Handler(Android.OS.Looper.MainLooper!));
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Tabnesia", $"Snapshot failed: {ex.Message}");
        }
    }

    sealed class CopyDone(Action<PixelCopyResult> done) : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
    {
        public void OnPixelCopyFinished(int copyResult) => done((PixelCopyResult)copyResult);
    }

    /// <summary>Lets go of a closed tab's snapshot.</summary>
    void ForgetSnapshot(BrowserTab tab)
    {
        snapshotOrder.Remove(tab);
        tab.Snapshot = null;
    }

    /// <summary>A tab beside the page while swiping: its snapshot, or its favicon and title.</summary>
    sealed class TabPeek
    {
        public readonly FrameLayout View;
        readonly ImageView image;
        readonly LinearLayout card;
        readonly ImageView icon;
        readonly TextView title;
        readonly MainActivity activity;

        public TabPeek(MainActivity activity)
        {
            this.activity = activity;
            var density = activity.Resources!.DisplayMetrics!.Density;
            View = new FrameLayout(activity) { Visibility = ViewStates.Gone, ImportantForAccessibility = ImportantForAccessibility.No };
            image = new ImageView(activity);
            image.SetScaleType(ImageView.ScaleType.FitXy);
            View.AddView(image, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

            card = new LinearLayout(activity) { Orientation = Orientation.Vertical };
            card.SetGravity(GravityFlags.Center);
            var pad = (int)(32 * density);
            card.SetPadding(pad, pad, pad, pad);
            icon = new ImageView(activity);
            card.AddView(icon, new LinearLayout.LayoutParams((int)(40 * density), (int)(40 * density)) { BottomMargin = (int)(16 * density) });
            title = new TextView(activity) { Gravity = GravityFlags.Center, TextSize = 16 };
            title.SetMaxLines(3);
            title.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
            card.AddView(title, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
            View.AddView(card, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        }

        public void Show(BrowserTab? tab)
        {
            View.Animate()!.Cancel();
            View.Alpha = 1f;
            if (tab is null)
            {
                Hide();
                return;
            }
            View.SetBackgroundColor(new Color(activity.GetColor(Resource.Color.page_background)));
            if (tab.Snapshot is { IsRecycled: false } snapshot)
            {
                image.SetImageBitmap(snapshot);
                image.Visibility = ViewStates.Visible;
                card.Visibility = ViewStates.Gone;
            }
            else
            {
                image.SetImageDrawable(null);
                image.Visibility = ViewStates.Gone;
                card.Visibility = ViewStates.Visible;
                if (tab.Favicon is { } favicon)
                    icon.SetImageBitmap(favicon);
                else
                    icon.SetImageResource(Resource.Drawable.ic_globe);
                var name = tab.PageTitle;
                title.Text = name.Length > 0 ? name : tab.Url.Length > 0 ? tab.Url : activity.GetString(Resource.String.new_tab);
                title.SetTextColor(new Color(activity.GetColor(Resource.Color.chrome_hint)));
            }
            View.Visibility = ViewStates.Visible;
        }

        public void Hide()
        {
            View.Visibility = ViewStates.Gone;
            View.Alpha = 1f;
            image.SetImageDrawable(null);
        }
    }
}
