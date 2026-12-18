namespace Tabnesia.Tests.Blocking;

public class FilterEngineTests
{
    static FilterEngine Engine(params string[] rules) => FilterEngine.Parse(new StringReader(string.Join("\n", rules)));

    static bool Blocks(string rule, string url, string? page = "site.com", RequestType type = RequestType.Script) =>
        Engine(rule).Match(url, page, type) is not null;

    [TestCase("||ads.com^", "https://ads.com/x", true)]
    [TestCase("||ads.com^", "https://cdn.ads.com/x", true)]
    [TestCase("||ads.com^", "https://ads.com", true)]
    [TestCase("||ads.com^", "https://ads.com:8080/x", true)]
    [TestCase("||ads.com^", "https://badads.com/x", false)]
    [TestCase("||ads.com^", "https://ads.com.example.org/x", false)]
    [TestCase("||ads.com^", "https://example.org/?u=https://ads.com/", false)]
    [TestCase("||ads.com^", "https://ads.com@example.org/x", false)]
    [TestCase("||ads.com/banner", "https://www.ads.com/banner.js", true)]
    [TestCase("||ads.com/banner", "https://www.ads.com/x/banner.js", false)]
    [TestCase("/banner/*/ad.", "https://x.com/banner/300/ad.js", true)]
    [TestCase("/banner/*/ad.", "https://x.com/banner/ad.js", false)]
    [TestCase("-ad-unit-", "https://x.com/top-ad-unit-1.js", true)]
    [TestCase("&ad_type=", "https://x.com/?a=b&AD_TYPE=1", true)]
    [TestCase("|https://x.com/a", "https://x.com/abc", true)]
    [TestCase("|https://x.com/a", "https://y.com/?https://x.com/a", false)]
    [TestCase("/ad.js|", "https://x.com/ad.js", true)]
    [TestCase("/ad.js|", "https://x.com/ad.js?v=1", false)]
    [TestCase("/ads^", "https://x.com/ads?x", true)]
    [TestCase("/ads^", "https://x.com/ads", true)]
    [TestCase("/ads^", "https://x.com/ads-free", false)]
    [TestCase(@"/ad[0-9]{3}\./", "https://x.com/AD123.js", true)]
    [TestCase(@"/ad[0-9]{3}\./", "https://x.com/ad12.js", false)]
    [TestCase("/Ad.js$match-case", "https://x.com/Ad.js", true)]
    [TestCase("/Ad.js$match-case", "https://x.com/ad.js", false)]
    public void Patterns(string rule, string url, bool blocked) => Assert.That(Blocks(rule, url), Is.EqualTo(blocked));

    [TestCase("||t.com^$third-party", "site.com", true)]
    [TestCase("||t.com^$third-party", "www.t.com", false)]
    [TestCase("||t.com^$third-party", null, true)]
    [TestCase("||t.com^$~third-party", "site.com", false)]
    [TestCase("||t.com^$domain=site.com", "www.site.com", true)]
    [TestCase("||t.com^$domain=site.com", "othersite.com", false)]
    [TestCase("||t.com^$domain=site.com", null, false)]
    [TestCase("||t.com^$domain=site.com|~shop.site.com", "shop.site.com", false)]
    [TestCase("||t.com^$domain=~site.com", "site.com", false)]
    [TestCase("||t.com^$domain=~site.com", "other.com", true)]
    public void Pages(string rule, string? page, bool blocked) => Assert.That(Blocks(rule, "https://t.com/x", page), Is.EqualTo(blocked));

    [Test]
    public void Types()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Blocks("||t.com^$script", "https://t.com/x", type: RequestType.Script), Is.True);
            Assert.That(Blocks("||t.com^$script", "https://t.com/x", type: RequestType.Image), Is.False);
            Assert.That(Blocks("||t.com^$~image", "https://t.com/x", type: RequestType.Image), Is.False);
            Assert.That(Blocks("||t.com^$~image", "https://t.com/x", type: RequestType.Script), Is.True);
            // The kinds of rule that once broke CNN's player and IMDb.
            Assert.That(Blocks("||brightline.tv^$~xmlhttprequest", "https://cdn.brightline.tv/config.json", type: RequestType.Xhr), Is.False);
            Assert.That(Blocks("||awswaf.com^$ping", "https://x.awswaf.com/verify", type: RequestType.Xhr), Is.False);
        });
    }

    [Test]
    public void Exceptions_win_unless_the_rule_is_important()
    {
        const string url = "https://ads.com/ok/x.js";
        Assert.That(Engine("||ads.com^", "@@||ads.com/ok/").Match(url, "site.com", RequestType.Script), Is.Null);
        Assert.That(Engine("||ads.com^", "@@||ads.com/ok/").Match("https://ads.com/no.js", "site.com", RequestType.Script), Is.Not.Null);
        Assert.That(Engine("||ads.com^$important", "@@||ads.com/ok/").Match(url, "site.com", RequestType.Script), Is.Not.Null);
        Assert.That(Engine("||ads.com^", "/ok/x.js$important", "@@||ads.com/ok/").Match(url, "site.com", RequestType.Script)?.Text, Is.EqualTo("/ok/x.js$important"));
    }

    [TestCase("! comment")]
    [TestCase("[Adblock Plus 2.0]")]
    [TestCase("")]
    [TestCase("||ads.com^$csp=worker-src")]
    [TestCase("||ads.com^$redirect=noop.js")]
    [TestCase("||ads.com^$popup")]
    [TestCase("||ads.com^$document")]
    [TestCase("||ads.com^$generichide")]
    [TestCase("/[unclosed/")]
    [TestCase("site.com##.ad")]
    public void Not_a_rule_for_requests(string line) => Assert.That(Filter.Parse(line), Is.Null);

    [TestCase("www.example.com", "example.com")]
    [TestCase("example.com", "example.com")]
    [TestCase("a.b.example.co.uk", "example.co.uk")]
    [TestCase("shop.com.au", "shop.com.au")]
    [TestCase("192.168.1.1", "192.168.1.1")]
    [TestCase("localhost", "localhost")]
    [TestCase("", "")]
    public void Base_domains(string host, string expected) => Assert.That(FilterRequest.BaseDomain(host), Is.EqualTo(expected));
}
