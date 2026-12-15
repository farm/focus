using Android.Views;

namespace Tabnesia;

/// <summary>
/// Dims the page while the keyboard or the "..." menu is up, so the eye goes to the
/// address bar or the menu. The dim layer (@color/page_dim, the dark theme's background
/// on both themes: a white fade looked like a frozen app) catches taps on the page.
/// </summary>
public partial class MainActivity
{
    const float DimAlpha = 0.42f;

    View webDim = null!;
    bool keyboardUp, menuUp;

    void SetUpDim()
    {
        webDim = FindViewById(Resource.Id.web_dim)!;
        // While dimmed, a tap on the page only puts the keyboard away; it never reaches the page.
        webDim.Click += (_, _) => address.ClearFocus();
        address.FocusChange += (_, _) => UpdateDim();
    }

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
        // Only for the address bar's keyboard: typing into a form on the page must not dim it.
        var dim = (keyboardUp && address.HasFocus) || menuUp;
        webDim.Animate()!.Cancel();
        webDim.Clickable = dim; // fading out, taps go to the page again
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
