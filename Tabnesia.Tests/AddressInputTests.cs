namespace Tabnesia.Tests;

public class AddressInputTests
{
    [TestCase("example.com", "https://example.com")]
    [TestCase("  example.com  ", "https://example.com")]
    [TestCase("example.com/a?b=c#d", "https://example.com/a?b=c#d")]
    [TestCase("example.com:8080/x", "https://example.com:8080/x")]
    [TestCase("bücher.de", "https://bücher.de")]
    [TestCase("example.xn--p1ai", "https://example.xn--p1ai")]
    public void Hosts_open_over_https(string typed, string url) => Assert.That(AddressInput.ToUrl(typed), Is.EqualTo(url));

    [TestCase("localhost", "http://localhost")]
    [TestCase("localhost:5000/x", "http://localhost:5000/x")]
    [TestCase("192.168.1.1", "http://192.168.1.1")]
    [TestCase("[::1]:8080", "http://[::1]:8080")]
    public void Local_hosts_and_IPs_open_over_http(string typed, string url) => Assert.That(AddressInput.ToUrl(typed), Is.EqualTo(url));

    [TestCase("http://example.com")]
    [TestCase("HTTPS://Example.com/Path")]
    [TestCase("about:blank")]
    [TestCase("data:text/plain,hi")]
    [TestCase("view-source:https://example.com")]
    public void Full_addresses_are_left_alone(string typed) => Assert.That(AddressInput.ToUrl(typed), Is.EqualTo(typed));

    [TestCase("cats", "cats")]
    [TestCase("what is example.com", "what%20is%20example.com")]
    [TestCase("c# & f#", "c%23%20%26%20f%23")]
    [TestCase("3.14", "3.14")]
    [TestCase("me@example.com", "me%40example.com")]
    [TestCase("javascript:alert(1)", "javascript%3Aalert%281%29")]
    [TestCase("file:///etc/hosts", "file%3A%2F%2F%2Fetc%2Fhosts")]
    public void Anything_else_is_searched(string typed, string query) =>
        Assert.That(AddressInput.ToUrl(typed), Is.EqualTo("https://www.google.com/search?q=" + query));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Nothing_typed_does_nothing(string? typed) => Assert.That(AddressInput.ToUrl(typed), Is.Empty);
}
