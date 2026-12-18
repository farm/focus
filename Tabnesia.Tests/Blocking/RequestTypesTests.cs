namespace Tabnesia.Tests.Blocking;

public class RequestTypesTests
{
    static RequestType Guess(string path, params (string Key, string Value)[] headers) =>
        RequestTypes.Guess("https://example.com" + path, path, headers.Select(h => KeyValuePair.Create(h.Key, h.Value)));

    [TestCase("script", "Script")]
    [TestCase("image", "Image")]
    [TestCase("style", "Stylesheet")]
    [TestCase("iframe", "Subdocument")]
    [TestCase("font", "Font")]
    [TestCase("video", "Media")]
    [TestCase("embed", "Object")]
    public void Sec_Fetch_Dest_decides(string dest, string type) =>
        Assert.That(Guess("/x.pdf", ("sec-fetch-dest", dest)).ToString(), Is.EqualTo(type));

    // The AWS WAF check IMDb needs is an ordinary fetch: it must not count as a possible ping.
    [Test]
    public void Fetches_are_not_pings()
    {
        Assert.That(Guess("/x", ("Sec-Fetch-Dest", "empty")), Is.EqualTo(RequestType.Xhr));
        Assert.That(Guess("/x", ("Sec-Fetch-Dest", "empty"), ("Ping-To", "https://a.com")), Is.EqualTo(RequestType.Ping));
    }

    // CNN's player config: without Sec-Fetch-Dest, these can still only be a script's request.
    [Test]
    public void Script_requests_are_recognised_without_Sec_Fetch_Dest()
    {
        Assert.That(Guess("/config.json"), Is.EqualTo(RequestType.Xhr));
        Assert.That(Guess("/config", ("Content-Type", "application/json")), Is.EqualTo(RequestType.Xhr));
        Assert.That(Guess("/config", ("Access-Control-Request-Method", "POST")), Is.EqualTo(RequestType.Xhr));
    }

    [TestCase("text/css,*/*;q=0.1", "Stylesheet")]
    [TestCase("image/avif,image/webp", "Image")]
    [TestCase("text/html,application/xhtml+xml", "Subdocument")]
    public void Then_the_Accept_header(string accept, string type) => Assert.That(Guess("/x", ("Accept", accept)).ToString(), Is.EqualTo(type));

    [TestCase("/a/b.JS", "Script")]
    [TestCase("/a.woff2", "Font")]
    [TestCase("/a.webp", "Image")]
    [TestCase("/a.m3u8", "Media")]
    public void Then_the_file_extension(string path, string type) => Assert.That(Guess(path).ToString(), Is.EqualTo(type));

    [Test]
    public void Unknown_could_be_several_things_but_not_a_ping_or_a_frame()
    {
        var type = Guess("/v1.2/collect");
        Assert.That(type.HasFlag(RequestType.Script | RequestType.Xhr | RequestType.Other), Is.True);
        Assert.That(type & (RequestType.Ping | RequestType.Subdocument), Is.EqualTo(RequestType.None));
    }

    [Test]
    public void Web_sockets_and_missing_headers()
    {
        Assert.That(RequestTypes.Guess("wss://example.com/x", "/x", null), Is.EqualTo(RequestType.WebSocket));
        Assert.DoesNotThrow(() => RequestTypes.Guess("https://example.com", null, null));
    }
}
