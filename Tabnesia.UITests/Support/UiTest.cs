using NUnit.Framework.Interfaces;

namespace Tabnesia.UITests;

/// <summary>A test that starts with the app as freshly installed, and not running yet.</summary>
[NonParallelizable] // one emulator
public abstract class UiTest
{
    private protected App App { get; private set; } = null!;
    private protected static TestSite Site => Suite.Site;

    [SetUp]
    public void StartApp()
    {
        App = new App(Suite.Driver);
        Adb.Shell("logcat -c");
        Adb.Shell("input keyevent KEYCODE_HOME");
        App.Reset();
        Site.Forget();
    }

    [TearDown]
    public void KeepEvidence()
    {
        if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed)
            return;
        var name = string.Concat(TestContext.CurrentContext.Test.Name.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        var file = Path.Combine(Suite.Results, name);
        File.WriteAllBytes(file + ".png", Adb.RunRaw("exec-out", "screencap", "-p"));
        File.WriteAllText(file + ".log", Adb.Run("logcat", "-d"));
        TestContext.AddTestAttachment(file + ".png");
        TestContext.Out.WriteLine($"Screenshot and log: {file}.png, .log");
    }
}
