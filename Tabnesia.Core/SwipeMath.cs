namespace Tabnesia;

/// <summary>The address bar swipe that switches tabs: how far the page follows, and whether letting go switches.</summary>
static class SwipeMath
{
    /// <summary>Dragged past this share of the width, letting go switches tabs.</summary>
    public const float SwitchFraction = 0.33f;
    /// <summary>How far the page follows the finger when there is no tab that way.</summary>
    public const float EdgeResistance = 0.25f;

    /// <summary>Which neighbour a drag leads to: 1 the next tab (finger right to left), -1 the previous one.</summary>
    public static int Direction(float dx) => dx < 0 ? 1 : -1;

    /// <summary>Where the page goes for a finger <paramref name="dx"/> from where the drag began.</summary>
    public static float Follow(float dx, int width, bool hasNeighbour) =>
        Math.Clamp(hasNeighbour ? dx : dx * EdgeResistance, -width, width);

    /// <summary>Letting go at <paramref name="dragX"/>: true to switch tabs (far enough, or flung that way), false to go back.</summary>
    public static bool Switches(float dragX, int width, float velocityX, float minFling, bool hasNeighbour)
    {
        var flung = Math.Abs(velocityX) >= minFling && Math.Sign(velocityX) == -Direction(dragX);
        return hasNeighbour && width > 0 && (Math.Abs(dragX) > width * SwitchFraction || flung);
    }
}
