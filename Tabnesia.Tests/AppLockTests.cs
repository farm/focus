namespace Tabnesia.Tests;

public class AppLockTests
{
    AppLock appLock = null!;

    [SetUp]
    public void SetUp() => appLock = new AppLock();

    bool Lock() => appLock.TryLock(enabled: true, hasTabsToHide: true, deviceSecure: true, testSession: false);

    //        setting tabs  secure test   locks
    [TestCase(true,  true,  true,  false, true)]
    [TestCase(false, true,  true,  false, false)]
    [TestCase(true,  false, true,  false, false)]
    [TestCase(true,  true,  false, false, false)]
    [TestCase(true,  true,  true,  true,  false)]
    public void Locks_only_when_it_can_and_should(bool enabled, bool tabs, bool secure, bool test, bool locks)
    {
        Assert.That(appLock.TryLock(enabled, tabs, secure, test), Is.EqualTo(locks));
        Assert.That(appLock.Locked, Is.EqualTo(locks));
    }

    [Test]
    public void Asks_once_each_time_it_locks()
    {
        Lock();
        Assert.That(appLock.TakePrompt(), Is.True);
        Assert.That(appLock.TakePrompt(), Is.False);
        Lock();
        Assert.That(appLock.TakePrompt(), Is.True);
    }

    [Test]
    public void Cancelling_stays_locked_and_does_not_ask_again()
    {
        Lock();
        appLock.TakePrompt();
        appLock.PromptStarted();
        appLock.PromptEnded();
        Assert.That(appLock.Locked, Is.True);
        Assert.That(appLock.TakePrompt(), Is.False);
    }

    [Test]
    public void The_PIN_screen_hiding_the_app_does_not_ask_again_after_a_cancel()
    {
        Lock();
        appLock.TakePrompt();
        appLock.PromptStarted();
        Lock(); // our own PIN screen stops the activity
        appLock.PromptEnded();
        Assert.That(appLock.TakePrompt(), Is.False);
    }

    [Test]
    public void Never_asks_when_unlocked() => Assert.That(appLock.TakePrompt(), Is.False);

    [Test]
    public void Unlocking_ends_the_prompt()
    {
        Lock();
        appLock.PromptStarted();
        appLock.Unlock();
        Assert.That((appLock.Locked, appLock.Authenticating), Is.EqualTo((false, false)));
    }
}
