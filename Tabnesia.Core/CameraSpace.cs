namespace Tabnesia;

/// <summary>The top row of the app's own screens in full screen, where it shares the top of the screen with the camera.</summary>
static class CameraSpace
{
    /// <summary>
    /// The margins that leave a camera on either side in dead space. One in the middle needs none:
    /// a row has its title at one end and at most a button at the other.
    /// </summary>
    /// <param name="left">The camera's area across the top edge (px); empty if there is none.</param>
    public static (int Left, int Right) RowMargins(int left, int right, int screenWidth)
    {
        if (right <= left)
            return (0, 0);
        if (right <= screenWidth / 2)
            return (right, 0);
        return left >= screenWidth / 2 ? (0, screenWidth - left) : (0, 0);
    }
}
