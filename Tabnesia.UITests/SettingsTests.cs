using System.Drawing;

namespace Tabnesia.UITests;

public class SettingsTests : UiTest
{
    /// <summary>The colour beside the page's title, which is the theme's background.</summary>
    Color Background()
    {
        var (title, size) = App.Place("settings_title");
        return App.Pixel(new Point(title.X + size.Width / 2 - 5, title.Y));
    }

    [Test]
    public void The_theme_changes_at_once_and_is_remembered()
    {
        App.LaunchBlank();
        App.OpenSettings();
        App.Tap("setting_theme_dark");
        Wait.Until(() => Background().GetBrightness() < 0.25, "a dark background");
        App.Tap("setting_theme_light");
        Wait.Until(() => Background().GetBrightness() > 0.75, "a light background");
        App.Tap("setting_theme_dark");
        Wait.Until(() => Background().GetBrightness() < 0.25, "a dark background");

        App.Kill();
        App.LaunchBlank();
        App.OpenSettings();
        Wait.Until(() => Background().GetBrightness() < 0.25, "a dark background after a restart");
    }

    [TestCase("setting_fullscreen", "false")]
    [TestCase("setting_lock", "true")]
    [TestCase("setting_adblock", "true")]
    [TestCase("setting_privacy", "true")]
    [TestCase("setting_cookies", "false")]
    public void A_switch_starts_as_documented_and_is_remembered(string setting, string initially)
    {
        string Checked() => App.ScrollTo(setting + "_switch").GetAttribute("checked") ?? "";
        var changed = initially == "true" ? "false" : "true";

        App.LaunchBlank();
        App.OpenSettings();
        Assert.That(Checked(), Is.EqualTo(initially));
        App.Tap(setting);
        Wait.For(Checked, changed, "the switch");

        App.Kill();
        App.LaunchBlank();
        App.OpenSettings();
        Assert.That(Checked(), Is.EqualTo(changed), "after a restart");
    }

    [Test]
    public void Full_screen_hides_the_status_bar_and_uses_its_space()
    {
        App.OpenPages("one");
        Assert.That(App.StatusBarShows, Is.True);
        var top = App.Top("web_container");
        Assert.That(top, Is.GreaterThan(0));

        App.OpenSettings();
        App.Tap("setting_fullscreen");
        Wait.Until(() => !App.StatusBarShows, "the status bar to go");
        App.Back();
        App.SeePage("one");
        Assert.That(App.Top("web_container"), Is.Zero);
        App.See("address");

        App.Kill();
        App.OpenPages("one");
        Wait.Until(() => !App.StatusBarShows, "no status bar after a restart");
        Wait.For(() => $"{App.Top("web_container")}", "0", "the page's top after a restart");

        App.OpenSettings();
        App.Tap("setting_fullscreen");
        Wait.Until(() => App.StatusBarShows, "the status bar to come back");
        App.Back();
        Wait.For(() => $"{App.Top("web_container")}", $"{top}", "the page's top");
    }

    [Test]
    public void Full_screen_uses_the_space_beside_the_camera_for_titles()
    {
        const string hole = "com.android.internal.display.cutout.emulation.hole";
        Adb.Shell($"cmd overlay enable {hole}"); // Android's own simulated camera hole
        try
        {
            App.OpenPages("one");
            App.OpenSettings();
            Assert.That(App.Top("settings_title"), Is.GreaterThan(0), "under the status bar");
            App.Tap("setting_fullscreen");
            Wait.Until(() => !App.StatusBarShows, "the status bar to go");
            Assert.That(App.Top("settings_title"), Is.Zero);
            App.Back();
            App.SeePage("one");
            Assert.That(App.Top("web_container"), Is.Zero);
            App.OpenTabList();
            Assert.That(App.Top("tabs_menu"), Is.LessThan(50));
        }
        finally
        {
            Adb.Shell($"cmd overlay disable {hole}");
        }
    }

    [TestCase(5, 1, TestName = "In full screen, a swipe from the top edge doesn't reload the page")]
    [TestCase(400, 2, TestName = "In full screen, pulling the page down still reloads it")]
    public void Full_screen_and_pull_to_refresh(int from, int loads)
    {
        App.OpenPages("one");
        App.OpenSettings();
        App.Tap("setting_fullscreen");
        Wait.Until(() => !App.StatusBarShows, "the status bar to go");
        App.Back();
        App.SeePage("one");

        App.Drag(new Point(540, from), new Point(540, from + 1500), 600);
        if (loads > 1)
            Wait.For(() => Site.Hits("page/one"), loads, "loads of the page");
        else
            Thread.Sleep(1500);
        Assert.That(Site.Hits("page/one"), Is.EqualTo(loads));
    }

    [Test]
    public void Full_screen_stays_on_after_fullscreen_video_and_under_menus()
    {
        App.OpenPage(Site.Url("fullscreen"), "Fullscreen");
        App.OpenSettings();
        App.Tap("setting_fullscreen");
        Wait.Until(() => !App.StatusBarShows, "the status bar to go");
        App.Back();

        App.TapText("Tap for fullscreen");
        App.SeeText("Now fullscreen");
        App.Back();
        App.SeeText("Tap for fullscreen");
        App.See("address");
        Assert.That(App.StatusBarShows, Is.False, "after fullscreen video");

        App.OpenMenu();
        Thread.Sleep(500); // time for a bar to slide in
        Assert.That(App.StatusBarShows, Is.False, "with the menu open");
        App.Back();

        App.GoHome();
        Wait.Until(() => App.StatusBarShows, "the status bar on the home screen");
        App.Launch();
        App.EnterPin();
        Wait.Until(() => !App.StatusBarShows, "no status bar after coming back");
    }

    [Test]
    public void About_opens_from_Settings_and_Back_returns_there()
    {
        App.LaunchBlank();
        App.OpenSettings();
        App.ScrollTo("setting_about").Click();
        App.See("about_title");
        App.SeeText("Open. Browse. Clear. Repeat.");
        App.Back();
        App.Gone("about_title");
        App.See("settings_title");
        App.Back();
        App.Gone("settings_title");
        App.See("address");
    }

    [Test]
    public void A_list_update_without_a_connection_says_so()
    {
        App.LaunchBlank();
        Adb.Shell("cmd connectivity airplane-mode enable");
        try
        {
            App.OpenSettings();
            App.ScrollTo("setting_adblock_update").Click();
            Wait.Until(() => App.TextOf("setting_adblock_list").StartsWith("Couldn't update the list", StringComparison.Ordinal),
                "the update to fail", 30);
            Assert.That(App.TextOf("setting_adblock_list"), Does.Contain("List from"), "the list in use is still shown");
        }
        finally
        {
            Adb.Shell("cmd connectivity airplane-mode disable");
        }
    }
}
