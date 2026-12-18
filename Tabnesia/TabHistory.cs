using Android.OS;
using Android.Webkit;

namespace Tabnesia;

/// <summary>Turns a WebView's back/forward list into a string and back (via WebView.SaveState).</summary>
static class TabHistory
{
    public static string? Capture(WebView view)
    {
        try
        {
            var bundle = new Bundle();
            if (view.SaveState(bundle) is null)
                return null; // nothing to save (blank tab)
            var parcel = Parcel.Obtain()!;
            try
            {
                bundle.WriteToParcel(parcel, 0);
                return Convert.ToBase64String(parcel.Marshall()!);
            }
            finally
            {
                parcel.Recycle();
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Tabnesia", $"Could not save tab history: {ex.Message}");
            return null;
        }
    }

    /// <summary>Restores the list and loads its current page; false if the data can't be used (e.g. after a WebView update).</summary>
    public static bool Restore(WebView view, string history)
    {
        try
        {
            var bytes = Convert.FromBase64String(history);
            var parcel = Parcel.Obtain()!;
            try
            {
                parcel.Unmarshall(bytes, 0, bytes.Length);
                parcel.SetDataPosition(0);
                var bundle = new Bundle();
                bundle.ReadFromParcel(parcel);
                return view.RestoreState(bundle) is { Size: > 0 };
            }
            finally
            {
                parcel.Recycle();
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Tabnesia", $"Could not restore tab history: {ex.Message}");
            return false;
        }
    }
}

/// <summary>Favicons as small base64 PNGs, for storing with a kept tab's history.</summary>
static class FaviconData
{
    const int MaxSize = 64; // px; the rows show them at 24dp

    public static string? Encode(Android.Graphics.Bitmap icon)
    {
        try
        {
            var bitmap = icon;
            var largest = Math.Max(icon.Width, icon.Height);
            if (largest > MaxSize)
            {
                var scale = (float)MaxSize / largest;
                bitmap = Android.Graphics.Bitmap.CreateScaledBitmap(icon,
                    Math.Max(1, (int)(icon.Width * scale)), Math.Max(1, (int)(icon.Height * scale)), true)!;
            }
            using var stream = new MemoryStream();
            bitmap.Compress(Android.Graphics.Bitmap.CompressFormat.Png!, 100, stream);
            if (!ReferenceEquals(bitmap, icon))
                bitmap.Recycle();
            return Convert.ToBase64String(stream.ToArray());
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("Tabnesia", $"Could not save a favicon: {ex.Message}");
            return null;
        }
    }

    public static Android.Graphics.Bitmap? Decode(string data)
    {
        try
        {
            var bytes = Convert.FromBase64String(data);
            return Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
