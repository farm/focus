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
