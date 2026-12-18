namespace Tabnesia.Tests.Blocking;

public class ElementHidingTests
{
    static FilterEngine Engine(params string[] rules) => FilterEngine.Parse(new StringReader(string.Join("\n", rules)));
    static string Css(string host, params string[] rules) => Engine(rules).HidingFor($"https://{host}/", host)?.Css ?? "";

    [Test]
    public void Generic_rules_apply_everywhere() =>
        Assert.That(Css("a.com", "##.ad", "##.banner"), Is.EqualTo(".ad,.banner{display:none!important}\n"));

    [TestCase("site.com", true)]
    [TestCase("www.site.com", true)]
    [TestCase("WWW.SITE.COM", true)]
    [TestCase("notsite.com", false)]
    [TestCase("site.org", false)]
    public void Site_rules(string host, bool hidden) => Assert.That(Css(host, "site.com##.ad").Contains(".ad"), Is.EqualTo(hidden));

    [Test]
    public void Any_ending_rules()
    {
        Assert.That(Css("www.google.co.uk", "google.*##.ad"), Does.Contain(".ad"));
        Assert.That(Css("www.google.de", "google.*##.ad"), Does.Contain(".ad"));
        Assert.That(Css("notgoogle.de", "google.*##.ad"), Is.Empty);
    }

    [Test]
    public void Exceptions_and_exclusions()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Css("site.com", "##.ad", "##.banner", "site.com#@#.ad"), Is.EqualTo(".banner{display:none!important}\n"));
            Assert.That(Css("other.com", "##.ad", "site.com#@#.ad"), Does.Contain(".ad"));
            Assert.That(Css("site.com", "~site.com##.ad"), Is.Empty);
            Assert.That(Css("other.com", "~site.com##.ad"), Does.Contain(".ad"));
            Assert.That(Css("site.com", "site.com##.ad", "#@#.ad"), Is.Empty);
        });
    }

    [Test]
    public void Sites_can_opt_out_of_generic_or_all_hiding()
    {
        string[] rules = ["##.ad", "site.com##.own"];
        Assert.That(Css("site.com", [.. rules, "@@||site.com^$generichide"]), Is.EqualTo(".own{display:none!important}\n"));
        Assert.That(Css("site.com", [.. rules, "@@||site.com^$specifichide"]), Is.EqualTo(".ad{display:none!important}\n"));
        Assert.That(Css("site.com", [.. rules, "@@||site.com^$elemhide"]), Is.Empty);
        Assert.That(Css("other.com", [.. rules, "@@||site.com^$elemhide"]), Does.Contain(".ad"));
    }

    [TestCase("site.com##.ad:has-text(Sponsored)")]
    [TestCase("site.com#?#div:-abp-contains(Ad)")]
    [TestCase("site.com#$#hide-if-contains Ad div")]
    public void Rules_that_need_script_are_skipped(string rule)
    {
        Assert.That(Css("site.com", rule), Is.Empty);
        Assert.That(Engine(rule).Count, Is.Zero, "nor are they taken for request rules");
    }

    [Test]
    public void Has_rules_become_plain_CSS() =>
        Assert.That(Css("site.com", "site.com#?#div:-abp-has(> .ad)"), Is.EqualTo("div:has(> .ad){display:none!important}\n"));

    [Test]
    public void Generic_rules_are_grouped_so_one_bad_selector_costs_little()
    {
        var hiding = Engine([.. Enumerable.Range(0, 1001).Select(i => $"##.ad{i}")]).HidingFor("https://a.com/", "a.com");
        Assert.That(hiding!.Value.Rules, Is.EqualTo(3));
    }
}
