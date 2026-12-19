namespace Tabnesia;

/// <summary>The top row of the app's own screens in full screen, where it has to fit around the camera and the rounded corners.</summary>
static class TopRow
{
    /// <summary>
    /// The margins that leave a camera on either side in dead space. One in the middle needs none:
    /// a row has its title at one end and at most a button at the other.
    /// </summary>
    /// <param name="left">The camera's area across the top edge (px); empty if there is none.</param>
    /// <param name="overlap">How far the row may reach into that area: its own padding keeps what it shows out of it.</param>
    public static (int Left, int Right) CameraMargins(int left, int right, int screenWidth, int overlap)
    {
        if (right <= left)
            return (0, 0);
        if (right <= screenWidth / 2)
            return (Math.Max(right - overlap, 0), 0);
        return left >= screenWidth / 2 ? (0, Math.Max(screenWidth - left - overlap, 0)) : (0, 0);
    }

    /// <summary>How far in from the side a rounded corner reaches, <paramref name="y"/> below the top of the screen.</summary>
    public static int CornerMargin(int radius, int y)
    {
        if (y >= radius)
            return 0;
        double up = radius - Math.Max(y, 0);
        return (int)Math.Ceiling(radius - Math.Sqrt((double)radius * radius - up * up));
    }
}
