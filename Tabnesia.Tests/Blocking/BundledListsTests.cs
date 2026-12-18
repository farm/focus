namespace Tabnesia.Tests.Blocking;

/// <summary>The lists the app ships with: whole, dated, and doing their job.</summary>
public class BundledListsTests
{
    static StreamReader Open(string file) => new(Path.Combine(TestContext.CurrentContext.TestDirectory, "Assets", file));

    static FilterEngine Parse(string file)
    {
        using var reader = Open(file);
        return FilterEngine.Parse(reader);
    }

    [TestCase("easylist.txt")]
    [TestCase("easyprivacy.txt")]
    [TestCase("fanboy-cookiemonster.txt")]
    public void Is_whole_and_has_a_date_we_can_read(string file)
    {
        var engine = Parse(file);
        Assert.That(engine.Count + engine.Hiding.Count, Is.GreaterThan(10_000));
        using var reader = Open(file);
        Assert.That(FilterList.ParseDate(FilterList.LastModified(reader)), Is.Not.Null);
    }

    [Test]
    public void Blocks_well_known_ads_and_trackers_but_not_ordinary_files()
    {
        FilterEngine ads = Parse("easylist.txt"), trackers = Parse("easyprivacy.txt");
        Assert.Multiple(() =>
        {
            Assert.That(ads.Match("https://securepubads.g.doubleclick.net/tag/js/gpt.js", "news.example", RequestType.Script), Is.Not.Null);
            Assert.That(trackers.Match("https://www.google-analytics.com/analytics.js", "news.example", RequestType.Script), Is.Not.Null);
            foreach (var list in new[] { ads, trackers })
            {
                Assert.That(list.Match("https://news.example/styles/main.css", "news.example", RequestType.Stylesheet), Is.Null);
                Assert.That(list.Match("https://upload.wikimedia.org/wikipedia/commons/a/a9/Example.jpg", "en.wikipedia.org", RequestType.Image), Is.Null);
            }
        });
    }
}
