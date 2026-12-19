namespace Tabnesia.Tests;

/// <summary>Fitting around the camera (on a screen 1080 wide) and the rounded corners in full screen.</summary>
public class TopRowTests
{
    [TestCase(0, 0, 0, 0, TestName = "No camera: no margins")]
    [TestCase(480, 600, 0, 0, TestName = "Camera in the middle: no margins")]
    [TestCase(200, 880, 0, 0, TestName = "Wide notch in the middle: no margins")]
    [TestCase(0, 188, 148, 0, TestName = "Camera on the left: a left margin")]
    [TestCase(60, 188, 148, 0, TestName = "Camera near the left: a left margin past it")]
    [TestCase(892, 1080, 0, 148, TestName = "Camera on the right: a right margin")]
    [TestCase(0, 30, 0, 0, TestName = "Camera within the row's own padding: no margin")]
    public void Camera_margins(int left, int right, int leftMargin, int rightMargin) =>
        Assert.That(TopRow.CameraMargins(left, right, 1080, 40), Is.EqualTo((leftMargin, rightMargin)));

    [TestCase(0, 40, 0, TestName = "Square corner: no margin")]
    [TestCase(100, 100, 0, TestName = "Below the corner: no margin")]
    [TestCase(100, 150, 0, TestName = "Well below the corner: no margin")]
    [TestCase(100, 0, 100, TestName = "At the very top: the whole radius")]
    [TestCase(100, 20, 40, TestName = "Beside the corner: as far as the curve reaches")]
    [TestCase(200, 40, 80, TestName = "Twice the size: twice the margin")]
    public void Corner_margin(int radius, int y, int margin) =>
        Assert.That(TopRow.CornerMargin(radius, y), Is.EqualTo(margin));
}
