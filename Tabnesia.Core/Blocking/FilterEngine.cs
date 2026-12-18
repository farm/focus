using System.Text.RegularExpressions;

namespace Tabnesia;

/// <summary>The parsed list: plain "||host^" rules in hash sets, the rest indexed by token.</summary>
sealed class FilterEngine
{
    readonly HashSet<string> blockedHosts = new();
    readonly HashSet<string> blockedThirdPartyHosts = new();
    readonly Dictionary<string, List<Filter>> blocks = new();
    readonly Dictionary<string, List<Filter>> exceptions = new();
    readonly List<Filter> untokenizedBlocks = new();
    readonly List<Filter> untokenizedExceptions = new();
    // Stand-in filters reported for hash-set hits.
    readonly Filter hostRule = new() { Text = "||host^" }, thirdPartyHostRule = new() { Text = "||host^$third-party" };

    public int Count { get; private set; }

    public readonly ElementHiding Hiding = new();
    readonly List<Filter> hideExceptions = new();
    string? lastHidingKey;
    (string Css, int Rules)? lastHiding;

    /// <summary>The element hiding stylesheet for a page (UI thread only), honouring the list's
    /// $generichide / $specifichide / $elemhide exceptions for it.</summary>
    public (string Css, int Rules)? HidingFor(string pageUrl, string host)
    {
        var page = new FilterRequest(pageUrl, host, RequestType.AnyRequest);
        HidingException off = 0;
        foreach (var f in hideExceptions)
        {
            if ((off & f.HideException) != f.HideException && f.Matches(page))
                off |= f.HideException;
        }
        if (off == HidingException.All)
            return null;

        var key = host + "|" + (int)off;
        if (key != lastHidingKey)
        {
            lastHiding = Hiding.Css(host, genericHide: off.HasFlag(HidingException.Generic), specificHide: off.HasFlag(HidingException.Specific));
            lastHidingKey = key;
        }
        return lastHiding;
    }

    public string Stats =>
        $"{Hiding.Count} hiding, {hideExceptions.Count} hiding exceptions, {blockedHosts.Count + blockedThirdPartyHosts.Count} hosts,{blocks.Count} block tokens, " +
        $"{untokenizedBlocks.Count} unindexed blocks, {exceptions.Count} exception tokens, {untokenizedExceptions.Count} unindexed exceptions";

    static readonly Regex PlainHost = new(@"^[a-z0-9.-]+\^$", RegexOptions.CultureInvariant);

    public static FilterEngine Parse(TextReader reader)
    {
        var engine = new FilterEngine();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] is '!' or '[' || engine.Hiding.TryAdd(line))
                continue;
            if (Filter.Parse(line) is { } filter)
                engine.Add(filter);
        }
        return engine;
    }

    void Add(Filter f)
    {
        Count++;
        if (f.HideException != 0)
        {
            hideExceptions.Add(f);
            return;
        }
        if (!f.Exception && !f.Important && f.HostAnchor && !f.EndAnchor && f.Regex is null &&
            f.Types == RequestType.AnyRequest && f.Domains is null && f.NotDomains is null && PlainHost.IsMatch(f.Pattern))
        {
            var host = f.Pattern[..^1];
            if (f.ThirdParty is null)
            {
                blockedHosts.Add(host);
                return;
            }
            if (f.ThirdParty == true)
            {
                blockedThirdPartyHosts.Add(host);
                return;
            }
        }

        var index = f.Exception ? exceptions : blocks;
        if (f.Token() is { } token)
        {
            if (!index.TryGetValue(token, out var list))
                index[token] = list = new List<Filter>(1);
            list.Add(f);
        }
        else
        {
            (f.Exception ? untokenizedExceptions : untokenizedBlocks).Add(f);
        }
    }

    /// <summary>The rule that blocks this request, or null when it may load.</summary>
    public Filter? Match(string url, string? pageHost, RequestType type)
    {
        var r = new FilterRequest(url, pageHost, type);
        var tokens = Tokens(r.UrlLower);

        Filter? block = null;
        for (var host = r.Host; host.Length > 0;)
        {
            if (blockedHosts.Contains(host))
            {
                block = hostRule;
                break;
            }
            if (r.ThirdParty && blockedThirdPartyHosts.Contains(host))
            {
                block = thirdPartyHostRule;
                break;
            }
            var dot = host.IndexOf('.');
            host = dot < 0 ? "" : host[(dot + 1)..];
        }
        block ??= Find(blocks, untokenizedBlocks, tokens, r, importantOnly: false);
        if (block is null)
            return null;
        if (block.Important)
            return block;
        // An @@ exception lets it through, unless an $important rule blocks it anyway.
        if (Find(exceptions, untokenizedExceptions, tokens, r, importantOnly: false) is null)
            return block;
        return Find(blocks, untokenizedBlocks, tokens, r, importantOnly: true);
    }

    static Filter? Find(Dictionary<string, List<Filter>> index, List<Filter> untokenized, HashSet<string> tokens, in FilterRequest r, bool importantOnly)
    {
        foreach (var token in tokens)
        {
            if (!index.TryGetValue(token, out var list))
                continue;
            foreach (var f in list)
            {
                if ((!importantOnly || f.Important) && f.Matches(r))
                    return f;
            }
        }
        foreach (var f in untokenized)
        {
            if ((!importantOnly || f.Important) && f.Matches(r))
                return f;
        }
        return null;
    }

    static HashSet<string> Tokens(string url)
    {
        var tokens = new HashSet<string>();
        for (var i = 0; i < url.Length;)
        {
            if (!FilterRequest.IsTokenChar(url[i]))
            {
                i++;
                continue;
            }
            var j = i;
            while (j < url.Length && FilterRequest.IsTokenChar(url[j]))
                j++;
            tokens.Add(url[i..j]);
            i = j;
        }
        return tokens;
    }
}
