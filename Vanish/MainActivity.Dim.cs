using Android.Views;

namespace Vanish;

/// <summary>
/// Dims the page while the keyboard or the "..." menu is up, so the eye goes to the
/// address bar or the menu. The dim layer (@color/page_dim, the dark theme's background
/// on both themes: a white fade looked like a frozen app) doesn't take touches.
/// </summary>
public partial class MainActivity
{
    const float DimAlpha = 0.42f;

    View webDim = null!;
    bool keyboardUp, menuUp;

    void SetUpDim() => webDim = FindViewById(Resource.Id.web_dim)!;

    void SetKeyboardUp(bool up)
    {
        keyboardUp = up;
        UpdateDim();
    }

    void SetMenuUp(bool up)
    {
        menuUp = up;
        UpdateDim();
    }

    void UpdateDim()
    {
        if (webDim is null)
            return; // insets can arrive before SetUpDim
        var dim = keyboardUp || menuUp;
        webDim.Animate()!.Cancel();
        if (dim)
        {
            webDim.Visibility = ViewStates.Visible;
            webDim.Animate()!.Alpha(DimAlpha).SetDuration(150).Start();
        }
        else if (webDim.Visibility == ViewStates.Visible)
        {
            webDim.Animate()!.Alpha(0f).SetDuration(150)
                .WithEndAction(new Java.Lang.Runnable(() => webDim.Visibility = ViewStates.Gone))!.Start();
        }
    }
}
