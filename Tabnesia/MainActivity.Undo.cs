using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace Tabnesia;

// "Closed <tab> · Undo": a bar above the bottom bar for a few seconds after a tab closes.
// The closed tab's WebView is kept alive (paused, off-screen) until then, so Undo brings
// it back exactly as it was, history and all.
public partial class MainActivity
{
    const int UndoMillis = 5000;

    sealed record ClosedTab(BrowserTab Tab, int Index, bool WasCurrent, bool WasParked);

    View undoBar = null!;
    TextView undoText = null!;
    TextView undoButton = null!;
    ClosedTab? closed;
    /// <summary>The blank tab opened because the last tab closed; Undo removes it again if unused.</summary>
    BrowserTab? autoBlank;
    Java.Lang.Runnable? undoTimeout;

    void SetUpUndo()
    {
        undoBar = FindViewById(Resource.Id.undo_bar)!;
        undoText = FindViewById<TextView>(Resource.Id.undo_text)!;
        undoButton = FindViewById<TextView>(Resource.Id.undo_button)!;
        undoButton.Click += (_, _) => UndoClose();
    }

    void RememberClosed(BrowserTab tab, int index, bool wasCurrent, bool parked)
    {
        FinishClosed(); // only the latest close can be undone
        (tab.View.Parent as ViewGroup)?.RemoveView(tab.View);
        tab.View.OnPause(); // stop media and JS while it waits
        closed = new ClosedTab(tab, index, wasCurrent, parked);
        autoBlank = null;

        var title = tab.PageTitle.Length > 0 ? tab.PageTitle : tab.Url;
        undoText.Text = GetString(Resource.String.tab_closed, new Java.Lang.String(title));
        if (undoTimeout is not null)
            undoBar.RemoveCallbacks(undoTimeout);
        undoTimeout = new Java.Lang.Runnable(() =>
        {
            HideUndoBar();
            FinishClosed();
        });
        undoBar.PostDelayed(undoTimeout, UndoMillis);

        undoBar.Animate()!.Cancel();
        if (undoBar.Visibility != ViewStates.Visible)
        {
            undoBar.Alpha = 0f;
            undoBar.TranslationY = 16 * Resources!.DisplayMetrics!.Density;
            undoBar.Visibility = ViewStates.Visible;
        }
        undoBar.Animate()!.Alpha(1f).TranslationY(0).SetDuration(150).Start();
    }

    /// <summary>The undo window is over: really destroy the closed tab.</summary>
    void FinishClosed()
    {
        if (closed is { } c)
        {
            closed = null;
            c.Tab.Destroy();
        }
    }

    void HideUndoBar()
    {
        if (undoTimeout is not null)
            undoBar.RemoveCallbacks(undoTimeout);
        undoTimeout = null;
        if (undoBar.Visibility != ViewStates.Visible)
            return;
        undoBar.Animate()!.Cancel();
        undoBar.Animate()!.Alpha(0f).SetDuration(150)
            .WithEndAction(new Java.Lang.Runnable(() => undoBar.Visibility = ViewStates.Gone))!
            .Start();
    }

    void UndoClose()
    {
        if (closed is not { } c)
            return;
        closed = null;
        HideUndoBar();

        if (c.WasParked)
            ForgetParked(c.Tab.Url); // open again, so no longer parked

        // Closing the last tab opened a fresh blank one; if it's still untouched, it goes.
        if (autoBlank is { } blank && tabs.Count == 1 && tabs[0] == blank && IsUnused(blank))
        {
            ParkFocus();
            tabs.Clear();
            current = -1;
            blank.Destroy();
        }
        autoBlank = null;

        var index = Math.Min(c.Index, tabs.Count);
        tabs.Insert(index, c.Tab);
        if (current >= 0 && index <= current)
            current++;
        if (c.WasCurrent || current < 0)
        {
            address.ClearFocus();
            ShowTab(index);
        }
        else
        {
            UpdateChrome();
        }
        SaveKept(); // a kept tab closed with X or a swipe is kept again
        if (TabScreenVisible)
            RefreshTabScreen();
    }

    void ApplyUndoColors()
    {
        // Inverted chrome colours, like a system snackbar.
        var card = new GradientDrawable();
        card.SetColor(GetColor(Resource.Color.chrome_foreground));
        card.SetCornerRadius(12 * Resources!.DisplayMetrics!.Density);
        undoBar.Background = card;
        undoText.SetTextColor(new Color(GetColor(Resource.Color.chrome_background)));
        undoButton.SetTextColor(new Color(GetColor(Resource.Color.undo_action)));
    }
}
