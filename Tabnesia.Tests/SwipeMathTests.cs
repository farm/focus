namespace Tabnesia.Tests;

public class SwipeMathTests
{
    const int Width = 1000;
    const float MinFling = 500;

    [TestCase(-340, 0, true)]     // dragged a third of the way
    [TestCase(340, 0, true)]
    [TestCase(-320, 0, false)]    // not quite
    [TestCase(-50, -600, true)]   // flung onwards
    [TestCase(50, 600, true)]
    [TestCase(-50, 600, false)]   // flung back
    [TestCase(-50, -400, false)]  // too slow to be a fling
    public void Letting_go(float dragX, float velocity, bool switches) =>
        Assert.That(SwipeMath.Switches(dragX, Width, velocity, MinFling, hasNeighbour: true), Is.EqualTo(switches));

    [Test]
    public void Never_switches_to_a_tab_that_is_not_there() =>
        Assert.That(SwipeMath.Switches(-900, Width, -5000, MinFling, hasNeighbour: false), Is.False);

    [Test]
    public void Never_switches_before_layout() =>
        Assert.That(SwipeMath.Switches(-900, 0, -5000, MinFling, hasNeighbour: true), Is.False);

    [TestCase(-100, true, -100)]
    [TestCase(-100, false, -25)]
    [TestCase(-5000, true, -Width)]
    [TestCase(5000, true, Width)]
    public void Page_follows_the_finger(float dx, bool hasNeighbour, float x) =>
        Assert.That(SwipeMath.Follow(dx, Width, hasNeighbour), Is.EqualTo(x));
}
