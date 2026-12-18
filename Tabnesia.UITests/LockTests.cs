namespace Tabnesia.UITests;

/// <summary>The lock, with the system's real PIN prompt.</summary>
public class LockTests : UiTest
{
    [Test]
    public void Leaving_with_a_tab_open_locks_until_the_PIN_is_entered()
    {
        App.OpenPages("one");
        App.GoHome();
        App.Launch();
        App.EnterPin();
        App.SeePage("one");
    }

    [Test]
    public void While_locked_nothing_of_the_tabs_can_be_read()
    {
        App.OpenPages("one");
        App.OpenTabList();
        App.GoHome();
        App.Launch();
        App.CancelPrompt();

        Assert.Multiple(() =>
        {
            Assert.That(App.ShowsText("Unlock to continue"));
            Assert.That(App.ShowsText("Page one"), Is.False, "the tab's title");
            Assert.That(App.ShowsText("This is Page one"), Is.False, "the page");
            Assert.That(App.Shows("tabs_title"), Is.False, "the tab list");
            Assert.That(App.Shows("address"), Is.False, "the address bar");
        });
    }

    [Test]
    public void The_Unlock_button_asks_again_after_a_cancelled_prompt()
    {
        App.OpenPages("one");
        App.GoHome();
        App.Launch();
        App.CancelPrompt();
        App.Tap("lock_button");
        App.EnterPin();
        App.SeePage("one");
    }

    [Test]
    public void Back_while_locked_leaves_the_app_and_keeps_the_tabs()
    {
        App.OpenPages("one", "two");
        App.GoHome();
        App.Launch();
        App.CancelPrompt();
        App.Back();
        App.SeeItLeave();

        App.Launch();
        App.EnterPin();
        App.TabCountIs(2);
    }

    [Test]
    public void A_blank_tab_is_nothing_to_lock()
    {
        App.LaunchBlank();
        App.GoHome();
        App.Launch();
        App.See("address");
        Assert.That(App.Locked, Is.False);
    }

    [Test]
    public void A_pinned_tab_locks_the_next_launch()
    {
        App.OpenPages("one");
        App.OpenTabList();
        App.TapDescribed("Pin tab");
        Wait.For(() => App.Described("Unpin tab"), 1, "pinned tabs");
        App.Kill();
        App.Launch();
        App.EnterPin();
        App.OpenTabList();
        App.TabsAre("Page one", "New tab");
    }

    [Test]
    public void With_the_lock_switched_off_the_app_just_comes_back()
    {
        App.OpenPages("one");
        App.OpenSettings();
        App.Tap("setting_lock");
        App.Back();
        App.GoHome();
        App.Launch();
        App.SeePage("one");
        Assert.That(App.Locked, Is.False);
    }

    [Test]
    public void Without_a_screen_lock_on_the_phone_there_is_no_lock()
    {
        Suite.ClearPin();
        try
        {
            App.OpenPages("one");
            App.GoHome();
            App.Launch();
            App.SeePage("one");
            App.OpenSettings();
            Assert.That(App.TextOf("setting_lock_summary"), Is.EqualTo("To use this, set up a screen lock on your phone first"));
        }
        finally
        {
            Suite.SetPin();
        }
    }
}
