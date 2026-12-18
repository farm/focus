using System.Drawing;

namespace Tabnesia.UITests;

/// <summary>The address bar, Back, the "..." menu, history, refresh and fullscreen.</summary>
public class BrowsingTests : UiTest
{
    [Test]
    public void A_typed_address_opens()
    {
        App.LaunchBlank();
        App.Type("address", $"localhost:{Site.Port}/page/one"); // no scheme, as people type it
        App.SeePage("one");
        App.AddressIs(Site.Url("page/one"));
        App.TabCountIs(1);
    }

    [Test]
    public void Back_leaves_the_address_bar_and_restores_the_address()
    {
        App.OpenPages("one");
        App.Tap("address");
        App.See("address").SendKeys("something else");
        Wait.Until(() =>
        {
            if (App.Address == Site.Url("page/one"))
                return true;
            App.Back(); // the first may only put the keyboard away
            Thread.Sleep(500);
            return false;
        }, "the page's address to return", 5);
        App.SeePage("one");
    }

    [Test]
    public void Back_retraces_the_pages_then_closes_the_app()
    {
        App.OpenPages("one");
        App.TapText("Go to two");
        App.SeePage("two");
        App.Back();
        App.SeePage("one");
        App.Back();
        Wait.Until(() => !App.Running, "the app to close");
    }

    [Test]
    public void The_menu_names_the_pages_Back_and_Forward_lead_to()
    {
        App.OpenPages("one");
        App.OpenMenu();
        Assert.That(App.RowEnabled("Back"), Is.False);
        Assert.That(App.RowEnabled("Forward"), Is.False);
        App.Back();

        App.TapText("Go to two");
        App.SeePage("two");
        App.OpenMenu();
        App.TapText("Page one"); // the Back row
        App.SeePage("one");

        App.OpenMenu();
        App.TapText("Page two"); // the Forward row
        App.SeePage("two");
    }

    [Test]
    public void History_lists_the_pages_newest_first_and_jumps_to_one()
    {
        App.OpenPages("one");
        App.TapText("Go to two");
        App.SeePage("two");
        App.OpenHistory();
        App.TabsAre("Page two", "Page one"); // the same rows as the tab list's
        App.TapText("Page one");
        App.SeePage("one");
        Assert.That(App.Shows("history_title"), Is.False);
    }

    [Test]
    public void History_of_a_blank_tab_is_empty_and_Back_closes_it()
    {
        App.LaunchBlank();
        App.OpenHistory();
        App.SeeText("Nothing here yet");
        App.Back();
        App.Gone("history_title");
        App.See("address");
    }

    [TestCase(1500, 2, TestName = "Pulling the page down reloads it")]
    [TestCase(250, 1, TestName = "A short pull does nothing")]
    public void Pull_to_refresh(int distance, int loads)
    {
        App.OpenPages("one");
        var (centre, _) = App.Place("web_frame");
        var top = centre.Y / 2;
        App.Drag(new Point(centre.X, top), new Point(centre.X, Math.Min(top + distance, centre.Y * 2 - 100)), 600);
        if (loads > 1)
            Wait.For(() => Site.Hits("page/one"), loads, "loads of the page");
        else
            Thread.Sleep(1500);
        Assert.That(Site.Hits("page/one"), Is.EqualTo(loads));
        App.SeePage("one");
    }

    [Test]
    public void Back_leaves_fullscreen_first()
    {
        App.OpenPage(Site.Url("fullscreen"), "Fullscreen");
        App.TapText("Tap for fullscreen");
        App.SeeText("Now fullscreen");
        App.Back();
        App.SeeText("Tap for fullscreen");
        App.AddressIs(Site.Url("fullscreen"));
    }

    [Test]
    public void Turning_the_phone_keeps_the_page()
    {
        App.OpenPages("one");
        try
        {
            Adb.Shell("settings put system user_rotation 1");
            Wait.Until(() => App.Place("bottom_bar").Size.Width > 1500, "the app to turn");
            App.SeePage("one");
            Assert.That(Site.Hits("page/one"), Is.EqualTo(1), "loads of the page");
        }
        finally
        {
            Adb.Shell("settings put system user_rotation 0");
        }
    }
}
