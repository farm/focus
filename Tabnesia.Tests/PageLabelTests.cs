namespace Tabnesia.Tests;

public class PageLabelTests
{
    const string Url = "https://example.com/a";

    [TestCase("Title", "example.com", "Title")]
    [TestCase(" ", "example.com", "example.com")]
    [TestCase(null, "example.com", "example.com")]
    [TestCase(Url, "example.com", "example.com")] // WebView's stand-in for no title
    [TestCase(null, null, Url)]
    public void Title_then_host_then_address(string? title, string? host, string label) =>
        Assert.That(PageLabel.For(title, Url, host), Is.EqualTo(label));

    [TestCase("12345", "12345")]
    [TestCase("123456", "1234…")]
    [TestCase("123 56", "123…")]
    public void Shortens_to_the_limit(string text, string shortened) => Assert.That(PageLabel.Shorten(text, 5), Is.EqualTo(shortened));
}
