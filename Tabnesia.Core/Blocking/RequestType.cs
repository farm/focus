namespace Tabnesia;

/// <summary>What a request fetches, as filter options name it. A request whose type can't be
/// told for sure carries every type it might be.</summary>
[Flags]
enum RequestType
{
    None = 0,
    Script = 1 << 0,
    Image = 1 << 1,
    Stylesheet = 1 << 2,
    Xhr = 1 << 3,
    Subdocument = 1 << 4,
    Media = 1 << 5,
    Font = 1 << 6,
    Object = 1 << 7,
    WebSocket = 1 << 8,
    Ping = 1 << 9,
    Other = 1 << 10,
    /// <summary>Not a request type we ever check (pages themselves aren't filtered), only parsed.</summary>
    Document = 1 << 11,
    Popup = 1 << 12,

    AnyRequest = Script | Image | Stylesheet | Xhr | Subdocument | Media | Font | Object | WebSocket | Ping | Other,
}

static class RequestTypes
{
    /// <summary>
    /// WebView doesn't say what a request is for. Sec-Fetch-Dest does, when present; otherwise
    /// guess from the Accept header and the file extension, and when that fails too, allow every
    /// type the request might be.
    /// </summary>
    /// <param name="path">The address's path, decoded, for its file extension.</param>
    public static RequestType Guess(string url, string? path, IEnumerable<KeyValuePair<string, string>>? headers)
    {
        string? dest = null, accept = null;
        bool ping = false, preflight = false, contentType = false;
        if (headers is not null)
        {
            foreach (var (key, value) in headers)
            {
                if (key.Equals("Sec-Fetch-Dest", StringComparison.OrdinalIgnoreCase))
                    dest = value;
                else if (key.Equals("Accept", StringComparison.OrdinalIgnoreCase))
                    accept = value;
                else if (key.Equals("Ping-From", StringComparison.OrdinalIgnoreCase) || key.Equals("Ping-To", StringComparison.OrdinalIgnoreCase))
                    ping = true;
                else if (key.Equals("Access-Control-Request-Method", StringComparison.OrdinalIgnoreCase))
                    preflight = true;
                else if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    contentType = true;
            }
        }

        if (url.StartsWith("ws", StringComparison.OrdinalIgnoreCase))
            return RequestType.WebSocket;
        // WebView doesn't always pass Sec-Fetch-Dest on. Without it, a CORS preflight (OPTIONS), a
        // request that sets its own Content-Type, or one for a .json file can only be a script's
        // fetch() or XMLHttpRequest. Taking those for any type let ||brightline.tv^$~xmlhttprequest
        // block CNN's player config, and the player asked again hundreds of times a second.
        if (preflight)
            return RequestType.Xhr;

        switch (dest)
        {
            case "script": case "worker": case "sharedworker": case "serviceworker": return RequestType.Script;
            case "image": return RequestType.Image;
            case "style": return RequestType.Stylesheet;
            case "iframe": case "frame": return RequestType.Subdocument;
            case "font": return RequestType.Font;
            case "audio": case "video": case "track": return RequestType.Media;
            case "object": case "embed": return RequestType.Object;
            // fetch(), XMLHttpRequest and pings all say "empty", and only a hyperlink ping says it
            // is one (Ping-From / Ping-To). Taking every fetch for a possible ping let $ping rules
            // block ordinary requests, such as the AWS WAF check IMDb needs before it shows anything.
            // The rest are xmlhttprequest only, as uBlock Origin types them, so rules that spare
            // scripts' requests ($~xmlhttprequest) spare them here too.
            case "empty": return ping ? RequestType.Ping : RequestType.Xhr;
        }

        if (accept is not null)
        {
            if (accept.StartsWith("text/css", StringComparison.Ordinal))
                return RequestType.Stylesheet;
            if (accept.StartsWith("image/", StringComparison.Ordinal))
                return RequestType.Image;
            if (accept.StartsWith("text/html", StringComparison.Ordinal))
                return RequestType.Subdocument;
        }
        if (contentType && dest is null)
            return RequestType.Xhr;

        path ??= "";
        var dot = path.LastIndexOf('.');
        var ext = dot >= 0 && dot > path.LastIndexOf('/') ? path[(dot + 1)..].ToLowerInvariant() : "";
        return ext switch
        {
            "js" or "mjs" => RequestType.Script,
            "json" => RequestType.Xhr,
            "css" => RequestType.Stylesheet,
            "png" or "jpg" or "jpeg" or "gif" or "webp" or "avif" or "svg" or "ico" or "bmp" => RequestType.Image,
            "woff" or "woff2" or "ttf" or "otf" or "eot" => RequestType.Font,
            "mp4" or "webm" or "m3u8" or "mp3" or "m4a" or "ogg" or "ts" or "vtt" => RequestType.Media,
            _ => (ping ? RequestType.Ping : 0) | RequestType.Script | RequestType.Xhr | RequestType.Media | RequestType.Font | RequestType.Other,
        };
    }
}
