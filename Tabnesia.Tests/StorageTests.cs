namespace Tabnesia.Tests;

/// <summary>What survives a close and what doesn't: the wipe, pinned tabs, settings and test sessions.</summary>
public class StorageTests
{
    TempFolder data = null!;
    string Files => data.At("files");

    [SetUp]
    public void SetUp()
    {
        data = new TempFolder();
        Directory.CreateDirectory(Files);
        AppEnvironment.Init(Files, allowTestSession: false);
    }

    [TearDown]
    public void TearDown()
    {
        AppEnvironment.Init(Files, allowTestSession: false);
        data.Dispose();
    }

    // ---------------------------------------------------------------- the wipe

    [TestCase("app_webview/Default/Cookies")]
    [TestCase("app_webview/Default/Local Storage/leveldb/000003.log")]
    [TestCase("databases/http_auth.db")]
    [TestCase("shared_prefs/WebViewChromiumPrefs.xml")]
    [TestCase("cache/WebView/Default/HTTP Cache/index")]
    [TestCase("files/something_new")]
    [TestCase("files/folder/inside")]
    [TestCase("files/pinned_tabs.txt.tmp")]
    [TestCase("some_future_folder/trace")]
    public void Wipe_deletes(string path)
    {
        data.Write(path);
        DiskWiper.Wipe(data.Root);
        Assert.That(data.Has(path), Is.False);
    }

    [TestCase("files/pinned_tabs.txt")]
    [TestCase("files/pinned_tabs.test.txt")]
    [TestCase("files/settings.txt")]
    [TestCase("files/settings.test.txt")]
    [TestCase("files/test_session")]
    [TestCase("files/easylist.txt")]
    [TestCase("files/easyprivacy.test.txt")]
    [TestCase("files/fanboy-cookiemonster.txt")]
    [TestCase("files/.__override__/arm64-v8a/Tabnesia.dll")]
    [TestCase("lib/libmonodroid.so")]
    [TestCase("code_cache/x")]
    public void Wipe_keeps(string path)
    {
        var file = data.Write(path, "kept");
        DiskWiper.Wipe(data.Root);
        Assert.That(File.ReadAllText(file), Is.EqualTo("kept"));
    }

    [Test]
    public void Wipe_empties_the_cache_but_leaves_its_folder()
    {
        data.Write("cache/a/b");
        DiskWiper.Wipe(data.Root);
        Assert.That(Directory.EnumerateFileSystemEntries(data.At("cache")), Is.Empty);
    }

    [Test]
    public void Wipe_without_a_folder_does_nothing()
    {
        Assert.DoesNotThrow(() => DiskWiper.Wipe(null));
        Assert.DoesNotThrow(() => DiskWiper.Wipe(data.At("missing")));
    }

    // ---------------------------------------------------------------- pinned tabs

    string PinnedFile => Path.Combine(Files, "pinned_tabs.txt");

    [Test]
    public void Pinned_tabs_come_back_as_they_were()
    {
        PinnedTabs.Load(Files);
        var icons = new Dictionary<string, string> { ["https://a.com/1"] = "AAA=", ["https://a.com/2"] = "AAA=", ["https://b.com/x:y"] = "BBB=" };
        PinnedTabs.Save(Files, [new("https://a.com/1", "A", "SGlzdG9yeQ==", icons), new("https://b.com", "B", null)], []);

        var loaded = PinnedTabs.Load(Files);
        Assert.That(loaded.Select(e => (e.Url, e.Title, e.History)),
            Is.EqualTo(new[] { ("https://a.com/1", "A", "SGlzdG9yeQ=="), ("https://b.com", "B", (string?)null) }));
        Assert.That(loaded[0].Icons, Is.EquivalentTo(icons));
        Assert.That(loaded[1].Icons, Is.Null);
        Assert.That(File.ReadAllText(PinnedFile).Split("AAA=").Length - 1, Is.EqualTo(1), "a shared icon is stored once");
    }

    [Test]
    public void Titles_cannot_break_the_file()
    {
        PinnedTabs.Load(Files);
        PinnedTabs.Save(Files, [new("https://a.com", "one\ttwo\r\nhttps://evil.com", null)], []);
        var loaded = PinnedTabs.Load(Files);
        Assert.That(loaded, Has.Count.EqualTo(1));
        Assert.That(loaded[0].Title, Is.EqualTo("one two  https://evil.com"));
    }

    [Test]
    public void Parked_tabs_are_saved_after_the_open_ones_without_duplicates()
    {
        PinnedTabs.Load(Files);
        PinnedTabs.Save(Files, [new("https://a.com", "open", null)], [new("https://a.com", "parked", null), new("https://b.com", "parked", null)]);
        Assert.That(PinnedTabs.Load(Files).Select(e => (e.Url, e.Title)), Is.EqualTo(new[] { ("https://a.com", "open"), ("https://b.com", "parked") }));
    }

    [Test]
    public void Unpinning_the_last_tab_deletes_the_file()
    {
        PinnedTabs.Load(Files);
        PinnedTabs.Save(Files, [new("https://a.com", "A", null)], []);
        Assert.That(PinnedFile, Does.Exist);
        PinnedTabs.Save(Files, [], []);
        Assert.That(PinnedFile, Does.Not.Exist);
    }

    [Test]
    public void Nothing_changed_writes_nothing()
    {
        File.WriteAllText(PinnedFile, "https://a.com\tA\t");
        var entries = PinnedTabs.Load(Files);
        File.Delete(PinnedFile); // a write would bring it back
        PinnedTabs.Save(Files, entries, []);
        Assert.That(PinnedFile, Does.Not.Exist);
    }

    [Test]
    public void Damaged_lines_are_skipped_and_damaged_icons_dropped()
    {
        File.WriteAllLines(PinnedFile, ["", "nonsense", "file:///etc/hosts\tx", "https://a.com", "https://b.com\tB\t\tAAA=\t0:https://b.com 7:https://c.com x:y"]);
        var loaded = PinnedTabs.Load(Files);
        Assert.That(loaded.Select(e => e.Url), Is.EqualTo(new[] { "https://a.com", "https://b.com" }));
        Assert.That(loaded[1].Icons!.Keys, Is.EqualTo(new[] { "https://b.com" }));
    }

    [Test]
    public void No_file_means_no_tabs() => Assert.That(PinnedTabs.Load(Files), Is.Empty);

    // ---------------------------------------------------------------- settings

    [Test]
    public void Settings_defaults()
    {
        AppSettings.Load(Files);
        Assert.That((AppSettings.LockEnabled, AppSettings.AdBlockEnabled, AppSettings.PrivacyBlockEnabled, AppSettings.CookieBlockEnabled, AppSettings.FullScreen, AppSettings.Theme),
            Is.EqualTo((true, true, true, false, false, AppTheme.System)));
        Assert.That(AppSettings.GetHits("ads"), Is.Zero);
    }

    [Test]
    public void Settings_are_remembered()
    {
        AppSettings.Load(Files);
        AppSettings.LockEnabled = AppSettings.AdBlockEnabled = AppSettings.PrivacyBlockEnabled = false;
        AppSettings.CookieBlockEnabled = AppSettings.FullScreen = true;
        AppSettings.Theme = AppTheme.Dark;
        AppSettings.SetHits("ads", 1234567);

        AppSettings.Load(Files);
        Assert.That((AppSettings.LockEnabled, AppSettings.AdBlockEnabled, AppSettings.PrivacyBlockEnabled, AppSettings.CookieBlockEnabled, AppSettings.FullScreen, AppSettings.Theme),
            Is.EqualTo((false, false, false, true, true, AppTheme.Dark)));
        Assert.That(AppSettings.GetHits("ads"), Is.EqualTo(1234567));
    }

    [Test]
    public void Damaged_settings_fall_back_to_defaults()
    {
        File.WriteAllLines(Path.Combine(Files, "settings.txt"), ["rubbish", "=x", "theme=purple", "lock=maybe", "fullscreen=maybe", "hits.ads=lots", " adblock = off "]);
        AppSettings.Load(Files);
        Assert.That((AppSettings.LockEnabled, AppSettings.FullScreen, AppSettings.Theme, AppSettings.GetHits("ads"), AppSettings.AdBlockEnabled),
            Is.EqualTo((true, false, AppTheme.System, 0L, false)));
    }

    // ---------------------------------------------------------------- test sessions

    [Test]
    public void Test_sessions_use_files_of_their_own()
    {
        data.Write("files/test_session");
        AppEnvironment.Init(Files, allowTestSession: true);
        Assert.That(AppEnvironment.IsTestSession, Is.True);
        Assert.That((AppEnvironment.KeptTabsFileName, AppEnvironment.SettingsFileName, AppEnvironment.FilterListFileName("easylist.txt")),
            Is.EqualTo(("pinned_tabs.test.txt", "settings.test.txt", "easylist.test.txt")));
    }

    [Test]
    public void Release_builds_ignore_the_test_marker()
    {
        data.Write("files/test_session");
        AppEnvironment.Init(Files, allowTestSession: false);
        Assert.That(AppEnvironment.IsTestSession, Is.False);
        Assert.That(AppEnvironment.KeptTabsFileName, Is.EqualTo("pinned_tabs.txt"));
    }
}
