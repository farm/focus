namespace Tabnesia.UITests;

/// <summary>Links from other apps, and the long-press menu for links in a page.</summary>
public class LinkTests : UiTest
{
    public enum Screen { Page, TabList, History, Settings, About }

    void Open(Screen screen)
    {
        switch (screen)
        {
            case Screen.TabList:
                App.OpenTabList();
                break;
            case Screen.History:
                App.OpenHistory();
                break;
            case Screen.Settings:
                App.OpenSettings();
                break;
            case Screen.About:
                App.OpenSettings();
                App.ScrollTo("setting_about").Click();
                App.See("about_title");
                break;
        }
    }

    [Test]
    public void A_link_from_another_app_opens_in_front_of([Values] Screen screen)
    {
        App.OpenPages("one");
        Open(screen);
        App.OpenPages("two");
        App.AddressIs(Site.Url("page/two"));
        App.TabCountIs(2);
    }

    [Test]
    public void A_link_tapped_while_locked_shows_after_unlocking_over([Values] Screen screen)
    {
        App.OpenPages("one");
        Open(screen);
        App.GoHome();
        App.OpenLink(Site.Url("page/two"));
        App.EnterPin();
        App.SeePage("two");
        App.AddressIs(Site.Url("page/two"));
    }

    [Test]
    public void A_link_from_another_app_ends_fullscreen()
    {
        App.OpenPage(Site.Url("fullscreen"), "Fullscreen");
        App.TapText("Tap for fullscreen");
        App.SeeText("Now fullscreen");
        App.OpenPages("two");
        App.GoneText("Now fullscreen");
        App.AddressIs(Site.Url("page/two"));
    }

    [Test]
    public void Open_in_new_tab_stays_on_the_page()
    {
        App.OpenPages("one");
        App.LongPressText("Go to two");
        App.TapText("Open in new tab");
        App.TabCountIs(2);
        App.AddressIs(Site.Url("page/one"));
        App.OpenTabList();
        App.TabsAre("Page one", "Page two");
    }

    [Test]
    public void Open_in_new_tab_and_switch_shows_the_link()
    {
        App.OpenPages("one");
        App.LongPressText("Go to two");
        App.TapText("Open in new tab and switch");
        App.SeePage("two");
        App.TabCountIs(2);
    }

    [Test]
    public void An_email_address_offers_to_write_or_copy()
    {
        App.OpenPage(Site.Url("email"), "Email");
        App.LongPressText("Write to someone");
        App.SeeText("Send email");
        App.SeeText("Copy email address");
    }

    [Test]
    public void A_window_opened_by_a_page_is_a_tab_and_Back_returns_to_the_page()
    {
        App.OpenPages("one");
        App.TapText("Open three in a window");
        App.SeePage("three");
        App.TabCountIs(2);
        App.Back();
        App.SeePage("one");
        App.TabCountIs(1);
    }
}
