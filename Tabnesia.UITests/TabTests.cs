using System.Drawing;

namespace Tabnesia.UITests;

/// <summary>The tab list, its menu, and swiping between tabs.</summary>
public class TabTests : UiTest
{
    [Test]
    public void The_list_shows_every_tab_and_switches_to_the_tapped_one()
    {
        App.OpenPages("one", "two", "three");
        App.TabCountIs(3);
        App.OpenTabList();
        App.TabsAre("Page one", "Page two", "Page three");
        Assert.That(App.TextOf("tabs_title"), Is.EqualTo("3 tabs"));
        App.TapText("Page two");
        App.SeePage("two");
        App.AddressIs(Site.Url("page/two"));
    }

    [Test]
    public void New_tab_opens_a_blank_one()
    {
        App.OpenPages("one");
        App.OpenTabList();
        App.Tap("new_tab_row_text");
        App.AddressIs("Search or enter address");
        App.TabCountIs(1); // blank tabs don't count
    }

    [Test]
    public void The_lists_own_field_opens_a_new_tab()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        App.Type("tabs_address", $"localhost:{Site.Port}/page/three");
        App.SeePage("three");
        App.TabCountIs(3);
    }

    [Test]
    public void Swiping_a_row_away_closes_its_tab()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        var row = App.SeeText("Page one");
        var y = row.Location.Y + row.Size.Height / 2;
        App.Drag(new Point(250, y), new Point(1000, y), 300);
        App.TabsAre("Page two");
    }

    [Test]
    public void Closing_the_shown_tab_shows_another()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        App.CloseTab("Page two");
        App.Back();
        App.SeePage("one");
        App.TabCountIs(1);
    }

    [Test]
    public void Close_all_asks_first_and_leaves_a_blank_tab()
    {
        App.OpenPages("one", "two");
        App.OpenTabList();
        App.Tap("tabs_menu");
        App.TapText("Close all tabs");
        App.SeeText("Close all 2 tabs?");
        App.TapText("Cancel");
        App.TabsAre("Page one", "Page two");

        App.Tap("tabs_menu");
        App.TapText("Close all tabs");
        App.TapText("Close");
        App.AddressIs("Search or enter address");
        Assert.That(App.Shows("undo_bar"), Is.False);
    }

    [Test]
    public void Close_others_keeps_the_shown_tab()
    {
        App.OpenPages("one", "two", "three");
        App.OpenTabList();
        App.TapText("Page two");
        App.OpenTabList();
        App.Tap("tabs_menu");
        App.TapText("Close other tabs");
        App.TapText("Close");
        App.TabsAre("Page two");
    }

    [Test]
    public void The_lists_menu_greys_out_what_would_change_nothing()
    {
        App.OpenPages("one");
        App.OpenTabList();
        App.Tap("tabs_menu");
        Assert.Multiple(() =>
        {
            Assert.That(App.RowEnabled("Close all tabs"), "Close all tabs");
            Assert.That(App.RowEnabled("Pin all tabs"), "Pin all tabs");
            Assert.That(App.RowEnabled("Unpin all tabs"), Is.False, "Unpin all tabs");
        });
    }

    [Test]
    public void Swiping_the_address_bar_moves_between_tabs()
    {
        App.OpenPages("one", "two");
        var (bar, size) = App.Place("address");
        var left = new Point(bar.X - size.Width * 2 / 5, bar.Y);
        var right = new Point(bar.X + size.Width * 2 / 5, bar.Y);

        App.Drag(bar, new Point(bar.X + 100, bar.Y), 600); // see The_first_quick_flick_of_the_address_bar_counts
        Thread.Sleep(600);
        App.Drag(left, right, 400);
        App.AddressIs(Site.Url("page/one"));
        App.SeePage("one");

        App.Drag(right, left, 400);
        App.AddressIs(Site.Url("page/two"));
        App.SeePage("two");
    }

    [Test]
    [Ignore("Known bug: the first quick flick after the app starts is ignored, and now and then a slower one; later ones work")]
    public void The_first_quick_flick_of_the_address_bar_counts()
    {
        App.OpenPages("one", "two");
        var (bar, size) = App.Place("address");
        App.Drag(new Point(bar.X - size.Width / 4, bar.Y), new Point(bar.X + size.Width * 2 / 5, bar.Y), 200);
        App.AddressIs(Site.Url("page/one"));
    }

    [Test]
    public void A_short_slow_drag_of_the_address_bar_stays_on_the_tab()
    {
        App.OpenPages("one", "two");
        var (bar, _) = App.Place("address");
        App.Drag(bar, new Point(bar.X + 120, bar.Y), 900);
        Thread.Sleep(600); // it slides back
        App.AddressIs(Site.Url("page/two"));
        App.SeePage("two");
    }
}
