namespace Tabnesia.UITests;

/// <summary>The "Closed … · Undo" bar, up for five seconds after a tab closes.</summary>
public class UndoTests : UiTest
{
    [Test]
    public void Undo_brings_the_tab_back_in_its_place()
    {
        App.OpenPages("one", "two", "three");
        App.OpenTabList();
        App.CloseTab("Page two");
        App.Tap("undo_button");
        App.TabsAre("Page one", "Page two", "Page three");
        App.Gone("undo_bar");
    }

    [Test]
    public void Undo_brings_the_tabs_history_back_too()
    {
        App.OpenPages("one");
        App.TapText("Go to two");
        App.SeePage("two");
        App.OpenTabList();
        App.CloseTab("Page two");
        App.Tap("undo_button");
        App.SeePage("two");
        App.Back();
        App.SeePage("one");
        App.TabCountIs(1); // and the blank tab that stood in for it is gone
    }

    [Test]
    public void The_bar_goes_away_by_itself()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        App.CloseTab("Page two");
        Assert.That(App.TextOf("undo_text"), Is.EqualTo("Closed Page two"));
        App.Gone("undo_bar", 8);
        App.TabsAre("Page one");
    }

    [Test]
    public void The_bar_is_gone_after_unlocking_later()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        App.CloseTab("Page two");
        App.See("undo_bar");
        App.GoHome();
        Thread.Sleep(6000); // past the bar's five seconds
        App.Launch();
        App.EnterPin();
        App.TabsAre("Page one");
        Assert.That(App.Shows("undo_bar"), Is.False);
    }
}
