namespace Tabnesia.UITests;

/// <summary>The blockers, against the lists the app ships with and a page that breaks their rules.</summary>
public class BlockingTests : UiTest
{
    void Open()
    {
        App.OpenPage(Site.UrlForBlocking("blocking"), "Blocking");
        App.SeeText("Page finished");
    }

    void Switch(string setting)
    {
        App.LaunchBlank();
        App.OpenSettings();
        App.ScrollTo(setting).Click();
        App.Back();
        App.Gone("settings_title");
    }

    [Test]
    public void Ads_and_trackers_are_blocked_from_the_start()
    {
        Open();
        Assert.Multiple(() =>
        {
            Assert.That(Site.Hits(TestSite.AdScript), Is.Zero, "requests for the ad");
            Assert.That(Site.Hits(TestSite.TrackerScript), Is.Zero, "requests for the tracker");
            Assert.That(App.ShowsText("No ad"));
            Assert.That(App.ShowsText("No tracker"));
        });
        App.GoneText("A hidden ad box");
        Assert.That(App.ShowsText("A cookie banner"), "cookie banners are left alone unless asked");
    }

    [Test]
    public void Ads_load_with_the_ad_blocker_off()
    {
        Switch("setting_adblock");
        Open();
        App.SeeText("The ad ran");
        App.SeeText("A hidden ad box");
        Assert.That(Site.Hits(TestSite.TrackerScript), Is.Zero, "requests for the tracker");
    }

    [Test]
    public void Trackers_load_with_the_tracker_blocker_off()
    {
        Switch("setting_privacy");
        Open();
        App.SeeText("The tracker ran");
        Assert.That(Site.Hits(TestSite.AdScript), Is.Zero, "requests for the ad");
    }

    [Test]
    public void Cookie_banners_are_hidden_when_asked()
    {
        Switch("setting_cookies");
        Open();
        App.GoneText("A cookie banner");
    }

    [Test]
    public void Settings_counts_what_was_blocked()
    {
        App.LaunchBlank();
        App.OpenSettings();
        App.ScrollTo("setting_privacy_list");
        Assert.That(App.TextOf("setting_privacy_list"), Does.EndWith("0 items blocked"));
        App.Back();

        Open();
        App.OpenSettings();
        App.ScrollTo("setting_privacy_list");
        Wait.Until(() => App.TextOf("setting_privacy_list").Contains("1 item blocked"), "the tracker to be counted");
    }
}
