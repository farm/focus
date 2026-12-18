namespace Tabnesia.Tests;

public class TabRulesTests
{
    sealed class Tab(string url = "https://example.com", Tab? opener = null, bool pinned = false) : ITab
    {
        public ITab? Opener => opener;
        public string Url => url;
        public bool Pinned => pinned;
        public bool IsUnused => url.Length == 0;
    }

    static Tab Blank() => new("");

    [Test]
    public void New_tabs_go_last()
    {
        Assert.That(TabRules.InsertIndex([new Tab(), new Tab()], null), Is.EqualTo(2));
        Assert.That(TabRules.InsertIndex([new Tab()], new Tab()), Is.EqualTo(1), "opener already closed");
    }

    [Test]
    public void Opened_links_go_after_their_opener_and_its_earlier_links()
    {
        var opener = new Tab();
        Assert.That(TabRules.InsertIndex([new Tab(), opener, new Tab()], opener), Is.EqualTo(2));
        Assert.That(TabRules.InsertIndex([opener, new Tab(opener: opener), new Tab(opener: opener), new Tab()], opener), Is.EqualTo(3));
    }

    [Test]
    public void Closing_returns_to_the_opener_then_the_last_viewed_then_the_left()
    {
        Tab a = new(), b = new(), c = new();
        List<Tab> tabs = [a, b, c];
        Assert.That(TabRules.IndexAfterClose(tabs, 3, opener: b, lastViewed: a), Is.EqualTo(1));
        Assert.That(TabRules.IndexAfterClose(tabs, 3, opener: null, lastViewed: a), Is.EqualTo(0));
        Assert.That(TabRules.IndexAfterClose(tabs, 3, opener: new Tab(), lastViewed: new Tab()), Is.EqualTo(2), "both gone");
        Assert.That(TabRules.IndexAfterClose(tabs, 0, null, null), Is.EqualTo(0), "no tab on the left");
    }

    [Test]
    public void Blank_tabs_are_reused_the_current_one_first()
    {
        Assert.That(TabRules.FindBlank([Blank(), new Tab(), Blank()], 2), Is.EqualTo(2));
        Assert.That(TabRules.FindBlank([new Tab(), Blank()], 0), Is.EqualTo(1));
        Assert.That(TabRules.FindBlank([new Tab()], 0), Is.EqualTo(-1));
        Assert.That(TabRules.FindBlank(new List<Tab>(), -1), Is.EqualTo(-1));
    }

    [Test]
    public void Blank_tabs_do_not_count() => Assert.That(TabRules.CountUsed([Blank(), new Tab(), new Tab()]), Is.EqualTo(2));

    [TestCase(0, "0")]
    [TestCase(99, "99")]
    [TestCase(100, "∞")]
    public void Counter(int count, string text) => Assert.That(TabRules.CounterText(count), Is.EqualTo(text));

    [Test]
    public void Menu_offers_only_what_would_change_something()
    {
        static (bool, bool, bool, bool) Menu(params List<Tab> tabs) =>
            (TabRules.CanCloseAll(tabs), TabRules.CanCloseOthers(tabs), TabRules.CanPinAll(tabs), TabRules.CanUnpinAll(tabs));

        Assert.Multiple(() =>
        {
            // close all, close others, pin all, unpin all
            Assert.That(Menu(Blank()), Is.EqualTo((false, false, false, false)));
            Assert.That(Menu(new Tab()), Is.EqualTo((true, false, true, false)));
            Assert.That(Menu(new Tab(pinned: true), Blank()), Is.EqualTo((true, true, false, true)));
            Assert.That(Menu(new Tab(pinned: true), new Tab()), Is.EqualTo((true, true, true, true)));
        });
    }

    [Test]
    public void The_current_tab_closes_last()
    {
        Tab a = new(), b = new(), c = new();
        Assert.That(TabRules.CloseOrder([a, b, c], a), Is.EqualTo(new[] { b, c, a }));
    }
}
