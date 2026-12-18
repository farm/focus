using System.Diagnostics;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;

namespace Tabnesia.UITests;

/// <summary>Once per run: the emulator, the app, the test site and Appium.</summary>
[SetUpFixture]
public sealed class Suite
{
    /// <summary>The test emulator's screen lock. Its AVD exists only for these tests.</summary>
    public const string Pin = "1234";

    /// <summary>The AVD the tests may erase: they refuse to run on any other, or on a phone.</summary>
    public const string Avd = "TabnesiaTest";

    internal static TestSite Site { get; private set; } = null!;
    internal static AndroidDriver Driver { get; private set; } = null!;

    /// <summary>Screenshots and logs of failed tests, and Appium's own log.</summary>
    internal static string Results { get; private set; } = "";

    Process? appium;

    [OneTimeSetUp]
    public void Start()
    {
        var serial = Environment.GetEnvironmentVariable("TABNESIA_UI_DEVICE");
        if (string.IsNullOrEmpty(serial))
            Assert.Ignore("UI tests need an emulator: run tools/ui-tests.ps1");
        if (!serial!.StartsWith("emulator-", StringComparison.Ordinal))
            Assert.Fail($"{serial} is not an emulator, and these tests erase the app's data.");
        Adb.Serial = serial;
        var avd = Adb.Run("emu", "avd", "name").Split('\n')[0].Trim();
        if (avd != Avd)
            Assert.Fail($"{serial} is the emulator {avd}, not {Avd}. These tests set a PIN and erase the app's data.");

        var project = Environment.GetEnvironmentVariable("TABNESIA_UI_PROJECT")!;
        Results = Path.Combine(project, "results");
        Directory.CreateDirectory(Results);
        foreach (var old in Directory.GetFiles(Results)) // not the folder itself: a terminal may be open in it
            File.Delete(old);

        PrepareDevice();
        Adb.Shell($"pm uninstall {App.Package}"); // a Debug build, signed with another key, would refuse the update
        Adb.Run("install", Environment.GetEnvironmentVariable("TABNESIA_UI_APK")!);

        Site = new TestSite();
        Adb.Run("reverse", $"tcp:{Site.Port}", $"tcp:{Site.Port}");

        StartAppium(project);
    }

    static void PrepareDevice()
    {
        // Other apps' "keeps stopping" dialogs would cover the app.
        Adb.Shell("settings put global hide_error_dialogs 1; svc power stayon true; settings put system accelerometer_rotation 0; settings put system user_rotation 0");
        // The system's animations between apps swallow taps. The app's own animations stay on.
        Adb.Shell("settings put global window_animation_scale 0; settings put global transition_animation_scale 0");
        SetPin();
        Adb.Shell("cmd connectivity airplane-mode disable; input keyevent KEYCODE_WAKEUP; wm dismiss-keyguard");
        // A locked phone asks for its PIN here; an unlocked one is already home.
        Wait.Until(() =>
        {
            if (!Adb.Shell("dumpsys window | grep isKeyguardShowing").Contains("=true"))
                return true;
            Adb.Shell($"wm dismiss-keyguard; sleep 1; input text {Pin}; input keyevent KEYCODE_ENTER; sleep 1");
            return false;
        }, "the emulator's lock screen to open", 30);
    }

    internal static void SetPin()
    {
        if (!Adb.Shell($"locksettings verify --old {Pin}").Contains("verified successfully") || !IsSecure())
            Adb.Shell($"locksettings set-pin {Pin}");
        Wait.Until(IsSecure, "the emulator to have a PIN");
    }

    internal static void ClearPin()
    {
        Adb.Shell($"locksettings clear --old {Pin}");
        Wait.Until(() => !IsSecure(), "the emulator to have no PIN");
    }

    static bool IsSecure() => !Adb.Shell("dumpsys lock_settings | grep CredentialType").Contains("None", StringComparison.OrdinalIgnoreCase);

    void StartAppium(string project)
    {
        using (var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        }
        // Appium itself, not npx: stopping npx would leave the server behind it running.
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = project, // where Appium finds its Android driver
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "node_modules/appium/index.js", "server", "--address", "127.0.0.1", "--port", $"{port}",
            "--log", Path.Combine(Results, "appium.log"), "--log-level", "error:debug" })
            start.ArgumentList.Add(arg);
        appium = Process.Start(start)!;

        var server = new Uri($"http://127.0.0.1:{port}");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        Wait.Until(() =>
        {
            if (appium.HasExited)
                throw new InvalidOperationException($"Appium stopped: see {Path.Combine(Results, "appium.log")}");
            try { return http.GetAsync(new Uri(server, "/status")).Result.IsSuccessStatusCode; }
            catch (AggregateException) { return false; }
        }, "Appium to start", 60);

        // No app here: the tests start and stop it themselves, as closing it is part of what they test.
        var options = new AppiumOptions { PlatformName = "Android", AutomationName = "UiAutomator2" };
        options.AddAdditionalAppiumOption("udid", Adb.Serial);
        options.AddAdditionalAppiumOption("noReset", true);
        options.AddAdditionalAppiumOption("skipUnlock", true);
        options.AddAdditionalAppiumOption("newCommandTimeout", 600);
        options.AddAdditionalAppiumOption("uiautomator2ServerInstallTimeout", 60000);
        Driver = new AndroidDriver(server, options, TimeSpan.FromMinutes(3));
        // Don't wait for pages to go quiet before each look at the screen: the tests wait for what they need.
        Driver.SetSetting("waitForIdleTimeout", 0);
    }

    int port;

    [OneTimeTearDown]
    public void Stop()
    {
        try { Driver?.Dispose(); }
        catch (Exception e) when (e is OpenQA.Selenium.WebDriverException or InvalidOperationException) { }
        if (appium is { HasExited: false })
            appium.Kill(entireProcessTree: true);
        appium?.Dispose();
        if (Site is not null)
        {
            Adb.Run("reverse", "--remove", $"tcp:{Site.Port}");
            Site.Dispose();
        }
    }
}
