using System.Diagnostics;
using System.Drawing;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;

namespace Tabnesia.UITests;

/// <summary>The app on the emulator, in the terms a person would use.</summary>
sealed class App(AndroidDriver driver)
{
    public const string Package = "app.tabnesia.browser";
    // .NET for Android's generated name for MainActivity.
    const string Activity = Package + "/crc64cc89c2eef1897b75.MainActivity";

    // ---------------------------------------------------------------- starting and leaving

    /// <summary>As freshly installed, and not running: the test starts it, from its icon or with a link.</summary>
    public void Reset() => Adb.Shell($"am force-stop {Package}; pm clear {Package}");

    /// <summary>Opens the app from its icon, or brings it back. With no tabs to show it opens a blank one.</summary>
    public void Launch() => Adb.Shell($"am start -W -n {Activity} -a android.intent.action.MAIN -c android.intent.category.LAUNCHER");

    /// <summary>
    /// Opens the app with no tabs to show: a blank tab, ready to type an address. Lets the keyboard
    /// come up first, as it moves everything; once in a while it doesn't, which is fine here.
    /// </summary>
    public void LaunchBlank()
    {
        Launch();
        for (var i = 0; i < 20 && !Adb.Shell("dumpsys input_method | grep mInputShown").Contains("mInputShown=true"); i++)
            Thread.Sleep(100);
    }

    /// <summary>A link tapped in another app. If Tabnesia isn't running, it starts with just that tab.</summary>
    public void OpenLink(string url) => Adb.Shell($"am start -W -n {Activity} -a android.intent.action.VIEW -d '{url}'");

    /// <summary>Opens one of the site's special pages, and waits for it.</summary>
    public void OpenPage(string url, string heading)
    {
        OpenLink(url);
        SeeText("This is " + heading);
    }

    public void GoHome()
    {
        Adb.Shell("input keyevent KEYCODE_HOME");
        SeeItLeave();
    }

    /// <summary>Waits until Android has put the app away, which is when it locks: a moment after it leaves the screen.</summary>
    public void SeeItLeave() =>
        Wait.Until(() => Adb.Shell($"dumpsys activity {Package} | grep mStopped").Contains("mStopped=true"), "the app to go to the background");

    /// <summary>Android ending the app's process, e.g. for memory or from the app's info page.</summary>
    public void Kill() => Adb.Shell($"am force-stop {Package}");

    public void Back() => Adb.Shell("input keyevent KEYCODE_BACK");

    public bool Running => Adb.Shell($"pidof {Package}").Length > 0;

    public bool InFront => Focus.Contains(Package + "/");

    /// <summary>The window that has the keys, e.g. the app's or the fingerprint prompt's.</summary>
    static string Focus => Adb.Shell("dumpsys window | grep mCurrentFocus");

    // ---------------------------------------------------------------- the screen

    static By Id(string id) => MobileBy.Id($"{Package}:id/{id}");
    static By Text(string text) => MobileBy.AndroidUIAutomator($"new UiSelector().text(\"{text}\")");

    IWebElement? Find(By by)
    {
        try { return driver.FindElement(by); }
        catch (NoSuchElementException) { return null; }
    }

    IWebElement Await(By by, string what)
    {
        IWebElement? found = null;
        Wait.Until(() => (found = Find(by)) is not null, what);
        return found!;
    }

    public bool Shows(string id) => Find(Id(id)) is not null;
    public bool ShowsText(string text) => Find(Text(text)) is not null;

    public IWebElement See(string id) => Await(Id(id), $"{id} on screen");
    public IWebElement SeeText(string text) => Await(Text(text), $"\"{text}\" on screen");
    public void Gone(string id, double seconds = 10) => Wait.Until(() => !Shows(id), $"{id} to go away", seconds);
    /// <summary>
    /// Waits for one of the site's plain pages ("one", "two", "three") to fill the screen. Judged by
    /// its colour: Android also reports text that the app's own screens cover, and WebView
    /// sometimes keeps reporting the previous page.
    /// </summary>
    public void SeePage(string name)
    {
        Wait.For(() => string.Join(", ", Screens.Where(Shows)), "", "screens over the page");
        Wait.For(PageOnScreen, name, "the page on screen, by its colour");
    }

    static string PageOnScreen()
    {
        var seen = ColourAt(0.9, 0.6);
        // Typing the PIN by key press leaves touch mode, where Android greys what has the focus by 12%.
        // Unlocking by finger doesn't.
        bool Is(Color page) => new[] { 1, 0.88 }.Any(light =>
            Math.Abs(seen.R - page.R * light) < 3 && Math.Abs(seen.G - page.G * light) < 3 && Math.Abs(seen.B - page.B * light) < 3);
        return TestSite.PageColours.FirstOrDefault(page => Is(page.Value)).Key ?? $"none of them ({seen})";
    }

    static readonly string[] Screens = ["tabs_title", "history_title", "settings_title", "about_title", "lock_text"];

    public void GoneText(string text) => Wait.Until(() => !ShowsText(text), $"\"{text}\" to go away");

    public void Tap(string id) => Retry(() => Still(() => See(id)).Click());
    public void TapText(string text) => Retry(() => Still(() => SeeText(text)).Click());

    /// <summary>The element once it has stopped moving, e.g. with the keyboard sliding up under it.</summary>
    static IWebElement Still(Func<IWebElement> find)
    {
        var element = find();
        var place = element.Location;
        Wait.Until(() =>
        {
            Thread.Sleep(60);
            element = find();
            var before = place;
            return (place = element.Location) == before;
        }, "the screen to stop moving");
        return element;
    }
    public string TextOf(string id) => Retry(() => See(id).Text);

    /// <summary>The screen can change between finding a thing and using it: look again, once or twice.</summary>
    static T Retry<T>(Func<T> action)
    {
        for (var tries = 1; ; tries++)
        {
            try { return action(); }
            catch (Exception e) when (tries < 4 && e is StaleElementReferenceException or NoSuchElementException) { Thread.Sleep(150); }
        }
    }

    static void Retry(Action action) => Retry(() => { action(); return true; });

    List<string> Texts(string id) => Retry(() => driver.FindElements(Id(id)).Select(e => e.Text).ToList());

    public void LongPressText(string text)
    {
        var at = Centre(Still(() => SeeText(text)));
        Adb.Shell($"input swipe {at.X} {at.Y} {at.X} {at.Y} 900");
    }

    static Point Centre(IWebElement element) =>
        new(element.Location.X + element.Size.Width / 2, element.Location.Y + element.Size.Height / 2);

    /// <summary>
    /// A quick flick, through the emulator's own touchscreen. "adb shell input swipe" won't do: it waits
    /// for the app to handle each movement, so whenever the app is briefly busy the finger stops too,
    /// and a flick arrives as a short drag that ends at a standstill.
    /// </summary>
    public static void Flick(Point from, Point to)
    {
        const int moves = 14, millisecondsApart = 15;
        var clock = Stopwatch.StartNew();
        var sent = new List<Process>();
        for (var i = 0; i <= moves + 1; i++) // the last one lifts the finger
        {
            while (clock.ElapsedMilliseconds < i * millisecondsApart)
                Thread.Sleep(1);
            var part = Math.Min(i, moves);
            sent.Add(Adb.Start("emu", "event", "mouse", $"{from.X + (to.X - from.X) * part / moves}",
                $"{from.Y + (to.Y - from.Y) * part / moves}", "0", i <= moves ? "1" : "0"));
        }
        foreach (var process in sent)
        {
            process.WaitForExit();
            process.Dispose();
        }
    }

    /// <summary>A slow finger drag; see <see cref="Flick"/> for quick ones.</summary>
    public static void Drag(Point from, Point to, int milliseconds) =>
        Adb.Shell($"input swipe {from.X} {from.Y} {to.X} {to.Y} {milliseconds}");

    public (Point Centre, Size Size) Place(string id)
    {
        var element = Retry(() => Still(() => See(id)));
        return (Centre(element), element.Size);
    }

    /// <summary>How far below the top of the screen something starts.</summary>
    public int Top(string id) => Retry(() => Still(() => See(id)).Location.Y);

    /// <summary>Whether the phone's own status bar (clock, battery) is on screen.</summary>
    public static bool StatusBarShows =>
        Adb.Shell("dumpsys window | grep -m1 'InsetsSource id=.* type=statusBars'").Contains("visible=true");

    /// <summary>The colour at a point of the screen.</summary>
    public static Color Pixel(Point at) => Read((_, _) => at);

    /// <summary>The colour at a point given as parts of the screen's width and height.</summary>
    static Color ColourAt(double x, double y) => Read((width, height) => new Point((int)(x * width), (int)(y * height)));

    static Color Read(Func<int, int, Point> where)
    {
        // Raw screencap: width, height, format and colour space (4 bytes each), then RGBA.
        var raw = Adb.RunRaw("exec-out", "screencap");
        var width = BitConverter.ToInt32(raw, 0);
        var at = where(width, BitConverter.ToInt32(raw, 4));
        var i = 16 + (at.Y * width + at.X) * 4;
        return Color.FromArgb(raw[i], raw[i + 1], raw[i + 2]);
    }

    // ---------------------------------------------------------------- address bar and menu

    public string Address => TextOf("address");

    public void AddressIs(string url) => Wait.For(() => Address, url, "the address bar");

    /// <summary>Types into a field and presses the keyboard's go key.</summary>
    public void Type(string id, string text)
    {
        Tap(id);
        Retry(() => See(id).SendKeys(text));
        Adb.Shell("input keyevent KEYCODE_ENTER");
    }

    public void OpenMenu()
    {
        Tap("menu_button");
        SeeText("Settings");
    }

    public void OpenSettings()
    {
        OpenMenu();
        TapText("Settings");
        See("settings_title");
    }

    public void OpenHistory()
    {
        OpenMenu();
        TapText("History");
        See("history_title");
    }

    /// <summary>Whether a menu row can be tapped: greyed-out rows are disabled, around their text.</summary>
    public bool RowEnabled(string label) =>
        Await(By.XPath($"//android.widget.TextView[@text=\"{label}\"]/.."), $"the {label} row").GetAttribute("enabled") == "true";

    /// <summary>Scrolls Settings until a control is in view, ready to be tapped.</summary>
    public IWebElement ScrollTo(string id)
    {
        Await(MobileBy.AndroidUIAutomator("new UiScrollable(new UiSelector().resourceId(\"" + Package + ":id/settings_scroll\"))" +
            $".scrollIntoView(new UiSelector().resourceId(\"{Package}:id/{id}\"))"), $"{id} in Settings");
        // Until the bounce at the end of the list is over (some 0.3 s, with everything already in
        // place), Android takes a tap as stopping it.
        Thread.Sleep(600);
        return See(id);
    }

    // ---------------------------------------------------------------- tabs

    public string TabCount => TextOf("tab_button");

    public void TabCountIs(int count) => Wait.For(() => TabCount, $"{count}", "the tab button's count");

    public void OpenTabList()
    {
        Tap("tab_button");
        See("tabs_title");
    }

    /// <summary>The open tab list's titles, top to bottom.</summary>
    public List<string> Tabs => Texts("tab_title");

    public void TabsAre(params string[] titles) =>
        Wait.For(() => string.Join(", ", Tabs), string.Join(", ", titles), "the tabs listed");

    public void CloseTab(string title) => TapDescribed($"Close {title}");

    /// <summary>The button a screen reader would announce with this description.</summary>
    public void TapDescribed(string description) =>
        Retry(() => Await(MobileBy.AccessibilityId(description), $"the \"{description}\" button").Click());

    public int Described(string description) => driver.FindElements(MobileBy.AccessibilityId(description)).Count;

    /// <summary>Opens the site's plain pages ("one", "two", "three"), each in its own tab.</summary>
    public void OpenPages(params string[] names)
    {
        foreach (var name in names)
        {
            OpenLink(Suite.Site.Url("page/" + name));
            SeePage(name);
        }
    }

    // ---------------------------------------------------------------- lock

    public bool Locked => Shows("lock_screen") || Prompting;

    /// <summary>The system's fingerprint or PIN prompt is up.</summary>
    static bool Prompting => Focus.Contains("BiometricPrompt");

    public void SeePrompt() => Wait.Until(() => Prompting, "the unlock prompt");

    public void EnterPin()
    {
        SeePrompt();
        Wait.Until(() =>
        {
            Thread.Sleep(700); // the prompt slides in before it takes the keys
            Adb.Shell($"input text {Suite.Pin}; input keyevent KEYCODE_ENTER; sleep 0.5");
            return !Prompting;
        }, "the PIN to be accepted", 15);
        Gone("lock_screen");
    }

    /// <summary>Backs out of the prompt, to the app's own lock screen.</summary>
    public void CancelPrompt()
    {
        SeePrompt();
        Wait.Until(() =>
        {
            if (!Prompting)
                return true;
            Back(); // the first one may only put the keyboard away
            Thread.Sleep(700);
            return !Prompting;
        }, "the prompt to close");
        See("lock_button");
    }
}
