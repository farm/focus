using System.Text.RegularExpressions;

namespace Tabnesia;

[Flags]
enum HidingException
{
    Generic = 1,
    Specific = 2,
    All = Generic | Specific,
}

/// <summary>One network filter rule.</summary>
sealed class Filter
{
    public required string Text;
    public string Pattern = "";
    public Regex? Regex;
    public bool Exception, Important, MatchCase, HostAnchor, StartAnchor, EndAnchor;
    /// <summary>For @@...$generichide / $specifichide / $elemhide: which element hiding the page
    /// opts out of. Such a rule says nothing about requests.</summary>
    public HidingException HideException;
    public RequestType Types = RequestType.AnyRequest;
    public bool? ThirdParty;
    public string[]? Domains, NotDomains;

    static readonly Regex OptionsText = new(@"^[\w~=|.,*-]+$", RegexOptions.CultureInvariant);

    /// <summary>The rule on a line of a filter list, or null for comments, element hiding rules
    /// and rules using options this engine doesn't support (those are skipped whole, never
    /// applied loosely).</summary>
    public static Filter? Parse(string line)
    {
        line = line.Trim();
        if (line.Length == 0 || line[0] is '!' or '[')
            return null;
        if (line.Contains("##") || line.Contains("#@#") || line.Contains("#?#") || line.Contains("#$#") ||
            line.Contains("#%#") || line.Contains("#@?#") || line.Contains("#@$#"))
            return null; // cosmetic

        var f = new Filter { Text = line };
        var rule = line;
        if (rule.StartsWith("@@", StringComparison.Ordinal))
        {
            f.Exception = true;
            rule = rule[2..];
        }

        var dollar = rule.LastIndexOf('$');
        if (dollar >= 0 && OptionsText.IsMatch(rule.AsSpan(dollar + 1)))
        {
            if (!f.ParseOptions(rule[(dollar + 1)..]))
                return null;
            rule = rule[..dollar];
        }
        if (f.HideException != 0 && !f.Exception)
            return null; // only meaningful as an exception
        if ((f.Types & RequestType.AnyRequest) == 0)
            return null; // popup / document only: nothing we filter

        if (rule.Length > 2 && rule[0] == '/' && rule[^1] == '/')
        {
            try
            {
                var options = RegexOptions.CultureInvariant | (f.MatchCase ? 0 : RegexOptions.IgnoreCase);
                f.Regex = new Regex(rule[1..^1], options, TimeSpan.FromMilliseconds(50));
            }
            catch (ArgumentException)
            {
                return null;
            }
            return f;
        }

        if (rule.StartsWith("||", StringComparison.Ordinal))
        {
            f.HostAnchor = true;
            rule = rule[2..];
        }
        else if (rule.StartsWith('|'))
        {
            f.StartAnchor = true;
            rule = rule[1..];
        }
        if (rule.EndsWith('|'))
        {
            f.EndAnchor = true;
            rule = rule[..^1];
        }
        if (!f.HostAnchor && !f.StartAnchor)
            rule = rule.TrimStart('*');
        if (rule.EndsWith('*'))
        {
            rule = rule.TrimEnd('*');
            f.EndAnchor = false;
        }
        f.Pattern = f.MatchCase ? rule : rule.ToLowerInvariant();
        return f;
    }

    bool ParseOptions(string options)
    {
        RequestType include = 0, exclude = 0;
        foreach (var option in options.Split(','))
        {
            var negated = option.StartsWith('~');
            var nameValue = negated ? option[1..] : option;
            var eq = nameValue.IndexOf('=');
            var name = eq >= 0 ? nameValue[..eq] : nameValue;
            var value = eq >= 0 ? nameValue[(eq + 1)..] : null;

            RequestType type = name switch
            {
                "script" => RequestType.Script,
                "image" => RequestType.Image,
                "stylesheet" or "css" => RequestType.Stylesheet,
                "xmlhttprequest" or "xhr" => RequestType.Xhr,
                "subdocument" or "frame" => RequestType.Subdocument,
                "media" => RequestType.Media,
                "font" => RequestType.Font,
                "object" => RequestType.Object,
                "websocket" => RequestType.WebSocket,
                "ping" => RequestType.Ping,
                "other" => RequestType.Other,
                "document" or "doc" => RequestType.Document,
                "popup" => RequestType.Popup,
                _ => 0,
            };
            if (type != 0)
            {
                if (negated)
                    exclude |= type;
                else
                    include |= type;
                continue;
            }

            switch (name)
            {
                case "third-party" or "3p":
                    ThirdParty = !negated;
                    break;
                case "first-party" or "1p":
                    ThirdParty = negated;
                    break;
                case "match-case":
                    MatchCase = true;
                    break;
                case "generichide" or "ghide":
                    HideException |= HidingException.Generic;
                    break;
                case "specifichide" or "shide":
                    HideException |= HidingException.Specific;
                    break;
                case "elemhide" or "ehide":
                    HideException |= HidingException.All;
                    break;
                case "important":
                    Important = true;
                    break;
                case "domain" or "from" when value is not null:
                    var domains = value.ToLowerInvariant().Split('|', StringSplitOptions.RemoveEmptyEntries);
                    Domains = NullIfEmpty(domains.Where(d => d[0] != '~'));
                    NotDomains = NullIfEmpty(domains.Where(d => d[0] == '~').Select(d => d[1..]));
                    break;
                default:
                    return false; // csp, rewrite, redirect, generichide...: not supported
            }
        }

        if (include != 0)
            Types = include;
        Types &= ~exclude;
        return true;
    }

    static string[]? NullIfEmpty(IEnumerable<string> items)
    {
        var array = items.ToArray();
        return array.Length > 0 ? array : null;
    }

    public bool Matches(in FilterRequest r)
    {
        if ((Types & r.Type) == 0)
            return false;
        if (ThirdParty is { } thirdParty && thirdParty != r.ThirdParty)
            return false;
        var page = r.PageHost;
        if (Domains is not null && (page is null || !Domains.Any(d => FilterRequest.IsSameOrSubdomain(page, d))))
            return false;
        if (NotDomains is not null && page is not null && NotDomains.Any(d => FilterRequest.IsSameOrSubdomain(page, d)))
            return false;

        if (Regex is not null)
        {
            try
            {
                return Regex.IsMatch(r.Url);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        var url = MatchCase ? r.Url : r.UrlLower;
        if (HostAnchor)
        {
            // At the start of the host or of any of its labels.
            for (var i = r.HostStart; i < r.HostEnd; i++)
            {
                if ((i == r.HostStart || url[i - 1] == '.') && MatchAt(url, i))
                    return true;
            }
            return false;
        }
        if (StartAnchor)
            return MatchAt(url, 0);

        var literal = LeadingLiteral();
        if (literal.Length == 0)
        {
            for (var i = 0; i <= url.Length; i++)
            {
                if (MatchAt(url, i))
                    return true;
            }
            return false;
        }
        for (var i = url.IndexOf(literal, StringComparison.Ordinal); i >= 0; i = url.IndexOf(literal, i + 1, StringComparison.Ordinal))
        {
            if (MatchAt(url, i))
                return true;
        }
        return false;
    }

    string LeadingLiteral()
    {
        var end = Pattern.AsSpan().IndexOfAny('*', '^');
        return end < 0 ? Pattern : Pattern[..end];
    }

    /// <summary>Matches the pattern (with * and ^) starting exactly at <paramref name="start"/>.</summary>
    bool MatchAt(string s, int start)
    {
        var p = Pattern;
        int si = start, pi = 0, starP = -1, starS = -1;
        while (true)
        {
            if (pi == p.Length)
            {
                if (!EndAnchor || si == s.Length)
                    return true;
            }
            else if (p[pi] == '*')
            {
                starP = pi++;
                starS = si;
                continue;
            }
            else if (si < s.Length && (p[pi] == '^' ? IsSeparator(s[si]) : p[pi] == s[si]))
            {
                pi++;
                si++;
                continue;
            }
            else if (p[pi] == '^' && si == s.Length)
            {
                pi++; // ^ also matches the end of the address
                continue;
            }

            if (starP < 0 || starS >= s.Length)
                return false;
            pi = starP + 1;
            si = ++starS;
        }
    }

    static bool IsSeparator(char c) =>
        c < 128 && !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.' or '%');

    /// <summary>
    /// A word of the pattern that every matching address must contain as a whole word (letters,
    /// digits, %), used to index the rule; null when there is none. Longest wins, common ones last.
    /// </summary>
    public string? Token()
    {
        if (Regex is not null)
            return null;
        string? best = null;
        var bestScore = 0;
        var p = Pattern.ToLowerInvariant();
        for (var i = 0; i < p.Length;)
        {
            if (!FilterRequest.IsTokenChar(p[i]))
            {
                i++;
                continue;
            }
            var j = i;
            while (j < p.Length && FilterRequest.IsTokenChar(p[j]))
                j++;
            var leftOk = i > 0 ? p[i - 1] != '*' : HostAnchor || StartAnchor;
            var rightOk = j < p.Length ? p[j] != '*' : EndAnchor;
            if (leftOk && rightOk)
            {
                var token = p[i..j];
                var score = token.Length + (CommonTokens.Contains(token) ? 0 : 100);
                if (score > bestScore)
                {
                    best = token;
                    bestScore = score;
                }
            }
            i = j;
        }
        return best;
    }

    static readonly HashSet<string> CommonTokens = new() { "http", "https", "www", "com", "net", "org", "js", "html", "php", "cdn", "static", "assets" };
}

/// <summary>A request in the form the filters check it.</summary>
readonly struct FilterRequest
{
    public readonly string Url, UrlLower;
    public readonly int HostStart, HostEnd;
    public readonly string Host;
    public readonly string? PageHost;
    public readonly bool ThirdParty;
    public readonly RequestType Type;

    public FilterRequest(string url, string? pageHost, RequestType type)
    {
        Url = url;
        UrlLower = url.ToLowerInvariant();
        Type = type;
        PageHost = pageHost?.ToLowerInvariant();

        var scheme = UrlLower.IndexOf("://", StringComparison.Ordinal);
        HostStart = scheme < 0 ? 0 : scheme + 3;
        var end = UrlLower.AsSpan(HostStart).IndexOfAny("/?#");
        HostEnd = end < 0 ? UrlLower.Length : HostStart + end;
        var at = UrlLower.LastIndexOf('@', HostEnd - 1, HostEnd - HostStart);
        if (at >= 0)
            HostStart = at + 1;
        var colon = UrlLower.IndexOf(':', HostStart, HostEnd - HostStart);
        if (colon >= 0 && UrlLower[HostStart] != '[')
            HostEnd = colon;
        Host = UrlLower[HostStart..HostEnd];

        ThirdParty = PageHost is null || BaseDomain(Host) != BaseDomain(PageHost);
    }

    public static bool IsTokenChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '%';

    public static bool IsSameOrSubdomain(string host, string domain) =>
        host.Length == domain.Length
            ? host == domain
            : host.Length > domain.Length && host.EndsWith(domain, StringComparison.Ordinal) && host[^(domain.Length + 1)] == '.';

    static readonly HashSet<string> SecondLevels = new() { "co", "com", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gob", "mil", "nic" };

    /// <summary>
    /// The registrable domain, roughly: the last two labels, or three under a country's
    /// second level like co.uk or com.au. (No public suffix list; good enough for "third-party".)
    /// </summary>
    public static string BaseDomain(string host)
    {
        if (host.Length == 0 || char.IsAsciiDigit(host[^1]) || host.Contains(':'))
            return host; // IP address
        var last = host.LastIndexOf('.');
        if (last <= 0)
            return host;
        var second = host.LastIndexOf('.', last - 1);
        if (second < 0)
            return host;
        var sld = host[(second + 1)..last];
        if (host.Length - last - 1 == 2 && SecondLevels.Contains(sld))
        {
            var third = host.LastIndexOf('.', second - 1);
            return third < 0 ? host : host[(third + 1)..];
        }
        return host[(second + 1)..];
    }
}
