namespace Tabnesia.Tests;

/// <summary>The camera in full screen, on a screen 1080 wide.</summary>
public class CameraSpaceTests
{
    [TestCase(0, 0, 0, 0, TestName = "No camera: no margins")]
    [TestCase(480, 600, 0, 0, TestName = "Camera in the middle: no margins")]
    [TestCase(200, 880, 0, 0, TestName = "Wide notch in the middle: no margins")]
    [TestCase(0, 188, 188, 0, TestName = "Camera on the left: a left margin")]
    [TestCase(60, 188, 188, 0, TestName = "Camera near the left: a left margin past it")]
    [TestCase(892, 1080, 0, 188, TestName = "Camera on the right: a right margin")]
    public void Row_margins(int left, int right, int leftMargin, int rightMargin) =>
        Assert.That(CameraSpace.RowMargins(left, right, 1080), Is.EqualTo((leftMargin, rightMargin)));
}
