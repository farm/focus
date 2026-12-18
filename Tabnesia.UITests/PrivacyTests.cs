namespace Tabnesia.UITests;

/// <summary>What the app is for: nothing a site stored survives closing it.</summary>
public class PrivacyTests : UiTest
{
    [Test]
    public void A_site_knows_the_visitor_during_a_session()
    {
        // The other tests here mean nothing unless the site really stores something.
        App.OpenPage(Site.Url("remember"), "Remember");
        App.SeeText("First visit");
        App.OpenPage(Site.Url("remember"), "Remember");
        App.SeeText("Been here before");
        Assert.That(Site.Last("remember").Cookies, Does.Contain("visited=yes"));
    }

    [Test]
    public void Closing_the_app_with_Back_forgets_the_visitor()
    {
        App.OpenPage(Site.Url("remember"), "Remember");
        App.SeeText("First visit");
        Wait.Until(() =>
        {
            App.Back();
            Thread.Sleep(600);
            return !App.Running;
        }, "the app to close", 10);
        VisitAsStranger();
    }

    [Test]
    public void So_does_the_next_start_after_Android_ended_the_app()
    {
        App.OpenPage(Site.Url("remember"), "Remember");
        App.SeeText("First visit");
        Thread.Sleep(2000); // time for the site's data to reach the disk
        App.Kill();
        VisitAsStranger();
    }

    void VisitAsStranger()
    {
        Site.Forget();
        App.OpenPage(Site.Url("remember"), "Remember");
        App.SeeText("First visit");
        Assert.That(Site.Last("remember").Cookies, Is.Empty);
    }
}
