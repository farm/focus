namespace Tabnesia.UITests;

/// <summary>Pinned tabs: the only ones that survive closing the app.</summary>
public class PinTests : UiTest
{
    void CloseAppWithBack()
    {
        Wait.Until(() =>
        {
            App.Back();
            Thread.Sleep(600);
            return !App.Running;
        }, "the app to close", 15);
    }

    void PinFirst()
    {
        App.OpenTabList();
        App.TapDescribed("Pin tab");
        Wait.For(() => App.Described("Unpin tab"), 1, "pinned tabs");
        App.Back();
        App.Gone("tabs_title");
    }

    [Test]
    public void Only_the_pinned_tab_reopens_after_closing_the_app()
    {
        App.OpenPages("one", "two");
        PinFirst();
        CloseAppWithBack(); // which closes the pinned tab on the way: it must still come back
        App.Launch();
        App.EnterPin();
        App.OpenTabList();
        App.TabsAre("Page one", "New tab");
    }

    [Test]
    public void A_pinned_tab_reopens_with_its_history()
    {
        App.OpenPages("one");
        App.TapText("Go to two");
        App.SeePage("two");
        PinFirst();
        App.Kill();
        App.Launch();
        App.EnterPin();
        App.OpenTabList();
        App.TapText("Page two");
        App.SeePage("two");
        App.Back();
        App.SeePage("one");
    }

    [Test]
    public void An_unpinned_tab_is_forgotten()
    {
        App.OpenPages("one");
        PinFirst();
        App.OpenTabList();
        App.TapDescribed("Unpin tab");
        App.Kill();
        App.Launch();
        App.AddressIs("Search or enter address");
        Assert.That(App.Locked, Is.False);
    }

    [Test]
    public void Closing_a_pinned_tab_from_the_list_forgets_it()
    {
        App.OpenPages("one", "two");
        PinFirst();
        App.OpenTabList();
        App.CloseTab("Page one");
        App.TabsAre("Page two");
        App.Kill();
        App.Launch();
        App.AddressIs("Search or enter address");
        Assert.That(App.Locked, Is.False);
    }

    [Test]
    public void Pin_all_and_unpin_all()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        App.Tap("tabs_menu");
        App.TapText("Pin all tabs");
        Wait.For(() => App.Described("Unpin tab"), 2, "pinned tabs");
        App.Tap("tabs_menu");
        Assert.That(App.RowEnabled("Pin all tabs"), Is.False);
        App.TapText("Unpin all tabs");
        Wait.For(() => App.Described("Pin tab"), 2, "unpinned tabs");
    }
}
