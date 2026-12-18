using System.Net;
using System.Text;

namespace Tabnesia.Tests.Blocking;

/// <summary>A list's life: the bundled copy, switching it on, updating it, its hit count.</summary>
public class FilterListTests
{
    const string Bundled = "[Adblock Plus 2.0]\n! Last modified: 08 Dec 2026 20:26 UTC\n||old.com^\n##.ad\n";
    static readonly string Newer = "[Adblock Plus 2.0]\n" + string.Concat(Enumerable.Range(0, 10_000).Select(i => $"||new{i}.com^\n"));

    sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => Task.FromResult(answer(Last = request));
    }

    TempFolder files = null!;
    FilterList list = null!;

    [SetUp]
    public void SetUp()
    {
        files = new TempFolder();
        AppEnvironment.Init(files.Root, allowTestSession: false);
        AppSettings.Load(files.Root);
        list = NewList();
    }

    [TearDown]
    public void TearDown()
    {
        Blocks("old.com"); // waits for any parsing still reading from the folder
        files.Dispose();
    }

    FilterList NewList()
    {
        var l = new FilterList("EasyList", "ads", "easylist.txt", "https://lists.test/easylist.txt");
        l.Init(_ => new MemoryStream(Encoding.UTF8.GetBytes(Bundled)), files.Root, enabled: true);
        return l;
    }

    static Server Sends(HttpStatusCode code, string text = "") => new(_ => new HttpResponseMessage(code) { Content = new StringContent(text) });
    bool Blocks(string host) => list.Match($"https://{host}/x.js", "site.com", RequestType.Script) is not null;

    [Test]
    public void Starts_with_the_bundled_list_and_its_date()
    {
        Assert.That(Blocks("old.com"), Is.True);
        Assert.That(list.CurrentList(), Is.EqualTo(new FilterList.ListInfo(false, null, new DateTime(2026, 12, 8, 20, 26, 0))));
    }

    [Test]
    public void Switched_off_blocks_and_hides_nothing()
    {
        Assert.That(Blocks("old.com"), Is.True); // also waits for it to be parsed
        Assert.That(list.HidingScript("https://a.com/", "a.com"), Is.Not.Null);
        list.SetEnabled(false);
        Assert.That(Blocks("old.com"), Is.False);
        Assert.That(list.HidingScript("https://a.com/", "a.com"), Is.Null);
        list.SetEnabled(true);
        Assert.That(Blocks("old.com"), Is.True);
    }

    [Test]
    public async Task An_update_is_used_at_once_and_kept()
    {
        list.DownloadHandler = Sends(HttpStatusCode.OK, Newer);
        Assert.That(await list.UpdateAsync(), Is.EqualTo(FilterList.UpdateResult.Updated));
        Assert.That((Blocks("new7.com"), Blocks("old.com")), Is.EqualTo((true, false)));
        Assert.That(list.CurrentList().Downloaded, Is.True);

        list = NewList(); // the next launch
        Assert.That(Blocks("new7.com"), Is.True);
    }

    [TestCase(HttpStatusCode.NotFound, "")]
    [TestCase(HttpStatusCode.OK, "<html>Sign in to the Wi-Fi</html>")]
    [TestCase(HttpStatusCode.OK, "[Adblock Plus 2.0]\n||only.com^\n")] // cut short
    public async Task A_bad_update_changes_nothing(HttpStatusCode code, string text)
    {
        list.DownloadHandler = Sends(code, text);
        Assert.That(await list.UpdateAsync(), Is.EqualTo(FilterList.UpdateResult.Failed));
        Assert.That(Blocks("old.com"), Is.True);
        Assert.That(list.CurrentList().Downloaded, Is.False);
    }

    [Test]
    public async Task No_connection_fails_quietly()
    {
        list.DownloadHandler = new Server(_ => throw new HttpRequestException("offline"));
        Assert.That(await list.UpdateAsync(), Is.EqualTo(FilterList.UpdateResult.Failed));
    }

    [Test]
    public async Task Asks_only_for_changes_since_the_last_download()
    {
        var first = Sends(HttpStatusCode.OK, Newer);
        list.DownloadHandler = first;
        await list.UpdateAsync();
        Assert.That(first.Last!.Headers.IfModifiedSince, Is.Null);

        var fetched = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(files.At("easylist.txt"), fetched);
        var second = Sends(HttpStatusCode.NotModified);
        list.DownloadHandler = second;
        Assert.That(await list.UpdateAsync(), Is.EqualTo(FilterList.UpdateResult.UpToDate));
        Assert.That(second.Last!.Headers.IfModifiedSince, Is.EqualTo(new DateTimeOffset(fetched)));
        Assert.That(list.CurrentList().FetchedUtc, Is.GreaterThan(fetched), "now counts as checked today");
        Assert.That(Blocks("new7.com"), Is.True);
    }

    [Test]
    public void Hits_are_saved_and_reset()
    {
        list.Hit();
        list.Hit(4);
        list.SaveHits();
        AppSettings.Load(files.Root);
        Assert.That(NewList().Hits, Is.EqualTo(5));
        list.ResetHits();
        AppSettings.Load(files.Root);
        Assert.That(NewList().Hits, Is.Zero);
    }

    [TestCase("08 Dec 2026 20:26 UTC", true)]
    [TestCase("8 Dec 2026 20:26 UTC", true)]
    [TestCase("2026-12-08 20:26 UTC", true)]
    [TestCase("last Tuesday", false)]
    [TestCase(null, false)]
    public void List_dates(string? header, bool readable) =>
        Assert.That(FilterList.ParseDate(header), Is.EqualTo(readable ? new DateTime(2026, 12, 8, 20, 26, 0) : (DateTime?)null));

    [Test]
    public void Selectors_cannot_break_out_of_the_script() =>
        Assert.That(FilterList.JsEscape("a'b\\c\r\n\u2028\u2029"), Is.EqualTo(@"a\'b\\c\r\n\u2028\u2029"));
}
