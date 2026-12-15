using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace Tabnesia;

/// <summary>
/// Shows in the address bar whether the tab is kept: the field takes the tint a kept tab's
/// card has in the tab list, and a small pin sits on the favicon's corner. A tap on the
/// favicon keeps the tab or stops keeping it (MainActivity.TabSwipe.cs tells it from a swipe).
/// </summary>
public partial class MainActivity
{
    ImageView addressPinBadge = null!;

    /// <summary>A small filled pin over the favicon's lower right corner.</summary>
    void SetUpPinBadge()
    {
        var density = Resources!.DisplayMetrics!.Density;
        addressPinBadge = new ImageView(this) { Visibility = ViewStates.Gone, ImportantForAccessibility = ImportantForAccessibility.No };
        addressPinBadge.SetImageResource(Resource.Drawable.ic_pin_filled);
        addressPinBadge.ImageTintList = ColorStateList.ValueOf(Color.White);
        var p = (int)(1.5 * density);
        addressPinBadge.SetPadding(p, p, p, p);
        var lp = new FrameLayout.LayoutParams((int)(13 * density), (int)(13 * density))
        {
            Gravity = GravityFlags.Start | GravityFlags.CenterVertical,
            MarginStart = (int)(25 * density),
            TopMargin = (int)(10 * density),
        };
        ((FrameLayout)addressIcon.Parent!).AddView(addressPinBadge, lp);
    }

    /// <summary>Tints the field and shows the pin when <paramref name="tab"/> is kept.</summary>
    void ApplyPinnedLook(BrowserTab? tab)
    {
        var pinned = tab?.Pinned == true;
        var accent = GetColor(Resource.Color.accent);
        var field = new Color(GetColor(Resource.Color.address_background));
        if (address.Background is GradientDrawable fieldBg)
            fieldBg.SetColor(pinned ? TabListAdapter.Blend(field, accent, 0.22f) : field);

        var disc = new GradientDrawable();
        disc.SetShape(ShapeType.Oval);
        disc.SetColor(accent);
        addressPinBadge.Background = disc;
        addressPinBadge.Visibility = pinned ? ViewStates.Visible : ViewStates.Gone;
    }
}
