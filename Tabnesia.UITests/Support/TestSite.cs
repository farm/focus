using System.Collections.Concurrent;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Tabnesia.UITests;

/// <summary>
/// The web pages the tests browse, served from this PC (the emulator reaches them through
/// "adb reverse"), so no test depends on a live site. Remembers every request, which is how
/// the tests see what the app really asked for: a blocked ad never arrives here.
/// </summary>
sealed class TestSite : IDisposable
{
    public sealed record Request(string Path, string Cookies);

    readonly HttpListener listener = new();
    ConcurrentQueue<Request> requests = new();

    public int Port { get; }

    public TestSite()
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        listener.Prefixes.Add($"http://localhost:{Port}/");
        listener.Prefixes.Add($"http://shop.localhost:{Port}/");
        listener.Start();
        _ = Task.Run(Serve);
    }

    public string Url(string path) => $"http://localhost:{Port}/{path}";

    /// <summary>The same page on a host EasyList has no exceptions for: it hides nothing on localhost or 127.0.0.1.</summary>
    public string UrlForBlocking(string path) => $"http://shop.localhost:{Port}/{path}";

    public int Hits(string path) => requests.Count(r => r.Path == "/" + path);

    public Request Last(string path) => requests.Last(r => r.Path == "/" + path);

    public void Forget() => requests = new();

    async Task Serve()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception) when (!listener.IsListening) { return; }
            _ = Task.Run(() => Answer(context));
        }
    }

    void Answer(HttpListenerContext context)
    {
        try
        {
            var path = context.Request.Url!.AbsolutePath;
            requests.Enqueue(new Request(path, context.Request.Headers["Cookie"] ?? ""));
            var response = context.Response;
            response.Headers["Cache-Control"] = "no-store"; // every load shows up in the requests
            var (type, body) = Content(path.TrimStart('/'));
            if (body is null)
            {
                response.StatusCode = 404;
                body = "";
            }
            if (path == "/remember")
                response.AddHeader("Set-Cookie", "visited=yes; Max-Age=31536000; Path=/");
            response.ContentType = type;
            var bytes = Encoding.UTF8.GetBytes(body);
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes);
            response.Close();
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
        {
            // The app went away mid-request.
        }
    }

    static (string Type, string? Body) Content(string path) => path switch
    {
        // These addresses match general rules in the app's own lists (EasyList, EasyPrivacy).
        AdScript => ("text/javascript", "document.getElementById('ad').textContent = 'The ad ran'"),
        TrackerScript => ("text/javascript", "document.getElementById('tracker').textContent = 'The tracker ran'"),
        "favicon.ico" => ("image/x-icon", null),
        "blocking" => Html("Blocking", $"""
            <p id="ad">No ad</p><p id="tracker">No tracker</p>
            <div id="above-footer-ads">A hidden ad box</div>
            <div id="aa-cookiebar">A cookie banner</div>
            <script src="/{AdScript}"></script><script src="/{TrackerScript}"></script>
            <p>Page finished</p>
            """),
        "remember" => Html("Remember", """
            <p id="seen"></p>
            <script>
              document.getElementById('seen').textContent = localStorage.visited ? 'Been here before' : 'First visit';
              localStorage.visited = 'yes';
            </script>
            """),
        "fullscreen" => Html("Fullscreen", """
            <div id="box" style="background:#234;color:#fff;font-size:28px;padding:60px 20px"
                 onclick="this.requestFullscreen()">Tap for fullscreen</div>
            <script>
              document.addEventListener('fullscreenchange', () => document.getElementById('box').textContent =
                document.fullscreenElement ? 'Now fullscreen' : 'Tap for fullscreen');
            </script>
            """),
        "email" => Html("Email", "<a href='mailto:someone@example.com'>Write to someone</a>"),
        _ when path.StartsWith("page/") => Html("Page " + path[5..], $$"""
            <style>html{background:{{ColorTranslator.ToHtml(PageColours[path[5..]])}}}</style>
            <a href="/page/two">Go to two</a>
            <a href="/page/three" target="_blank">Open three in a window</a>
            <div style="height:3000px"></div>
            """),
        _ => ("text/plain", null),
    };

    /// <summary>Each page's background, so the tests can tell from the screen itself which one shows.</summary>
    public static readonly Dictionary<string, Color> PageColours = new()
    {
        ["one"] = Color.FromArgb(190, 215, 255),
        ["two"] = Color.FromArgb(255, 215, 170),
        ["three"] = Color.FromArgb(190, 240, 190),
    };

    public const string AdScript = "js/flyad.js";
    public const string TrackerScript = "adobe-analytics.js";

    static (string, string) Html(string title, string body) => ("text/html; charset=utf-8", $$"""
        <!doctype html><html><head><title>{{title}}</title>
        <meta name="viewport" content="width=device-width">
        <style>body{font:20px sans-serif} a{display:block;padding:24px 8px}</style></head>
        <body><h1>This is {{title}}</h1>{{body}}</body></html>
        """);

    public void Dispose() => listener.Close();
}
