using System.Text;

namespace Tabnesia;

/// <summary>
/// The list's element hiding rules ("##selector", "site.com##selector", "site.com#@#selector"
/// exceptions, and "#?#" rules that need nothing beyond CSS :has()), turned into a stylesheet
/// per site. Rules that need script (:has-text, :xpath, snippets...) are skipped.
/// </summary>
sealed class ElementHiding
{
    /// <summary>Generic selectors per CSS rule. One unsupported selector voids its whole rule,
    /// so groups stay small (Adblock Plus injects these lists the same way).</summary>
    const int GroupSize = 400;
    internal const string Hide = "{display:none!important}\n";

    readonly List<string> generic = new();
    readonly HashSet<string> genericSet = new();
    readonly List<Rule> genericWithExclusions = new(); // "~site##sel" and generic #?# rules
    readonly Dictionary<string, List<Rule>> specific = new();
    readonly HashSet<string> globalExceptions = new();
    readonly Dictionary<string, HashSet<string>> exceptions = new();
    string? genericCss;
    int genericRules;

    sealed record Rule(string Selector, string[]? NotDomains);

    static readonly string[] NeedsScript =
    {
        ":has-text", ":-abp-contains", ":-abp-properties", ":xpath", ":upward", ":matches-", ":min-text-length",
        ":watch-attr", ":remove", ":style(", ":others", ":if(", ":if-not(", ":nth-ancestor", ":contains(",
    };

    public int Count { get; private set; }

    /// <summary>True if the line is an element hiding rule (used or skipped), false for anything else.</summary>
    public bool TryAdd(string line)
    {
        int sep = -1, sepLength = 0;
        bool exception = false, extended = false;
        for (var i = line.IndexOf('#'); i >= 0; i = line.IndexOf('#', i + 1))
        {
            var rest = line.AsSpan(i);
            if (rest.StartsWith("##")) { sepLength = 2; }
            else if (rest.StartsWith("#@#")) { sepLength = 3; exception = true; }
            else if (rest.StartsWith("#?#")) { sepLength = 3; extended = true; }
            else if (rest.StartsWith("#@?#")) { sepLength = 4; exception = extended = true; }
            else if (rest.StartsWith("#$#") || rest.StartsWith("#@$#") || rest.StartsWith("#%#") || rest.StartsWith("#@%#"))
                return true; // snippets / scripts: not supported
            else continue;
            sep = i;
            break;
        }
        if (sep < 0)
            return false;

        var selector = line[(sep + sepLength)..].Trim();
        if (extended)
            selector = selector.Replace(":-abp-has(", ":has(");
        if (selector.Length == 0 || NeedsScript.Any(s => selector.Contains(s, StringComparison.Ordinal)))
            return true;

        var domains = line[..sep].ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var include = domains.Where(d => d[0] != '~').ToArray();
        var exclude = domains.Where(d => d[0] == '~').Select(d => d[1..]).ToArray();
        Count++;

        if (exception)
        {
            if (include.Length == 0)
                globalExceptions.Add(selector);
            foreach (var d in include)
            {
                if (!exceptions.TryGetValue(d, out var set))
                    exceptions[d] = set = new HashSet<string>();
                set.Add(selector);
            }
            return true;
        }

        var rule = new Rule(selector, exclude.Length > 0 ? exclude : null);
        if (include.Length == 0)
        {
            // Extended (:has) rules each get their own CSS rule: older WebViews without :has
            // then lose only that rule.
            if (rule.NotDomains is null && !extended)
            {
                if (genericSet.Add(selector))
                    generic.Add(selector);
            }
            else
            {
                genericWithExclusions.Add(rule);
            }
            return true;
        }
        foreach (var d in include)
        {
            if (!specific.TryGetValue(d, out var list))
                specific[d] = list = new List<Rule>(1);
            list.Add(rule);
        }
        return true;
    }

    /// <summary>
    /// The stylesheet for a page on <paramref name="host"/>, and how many CSS rules it has; null
    /// when nothing applies. <paramref name="genericHide"/> leaves out the rules for every site,
    /// <paramref name="specificHide"/> the ones for this site.
    /// </summary>
    public (string Css, int Rules)? Css(string host, bool genericHide, bool specificHide)
    {
        var keys = DomainKeys(host.ToLowerInvariant());
        HashSet<string>? excepted = null;
        foreach (var key in keys)
        {
            if (exceptions.TryGetValue(key, out var set))
                (excepted ??= new HashSet<string>()).UnionWith(set);
        }
        bool Skip(Rule rule) =>
            globalExceptions.Contains(rule.Selector) || excepted?.Contains(rule.Selector) == true ||
            rule.NotDomains?.Any(keys.Contains) == true;

        var css = new StringBuilder();
        var rules = 0;
        if (!genericHide)
        {
            if (excepted is not null && excepted.Overlaps(genericSet))
            {
                rules += AppendGeneric(css, excepted); // this site un-hides some: build without them
            }
            else
            {
                if (genericCss is null)
                {
                    var all = new StringBuilder();
                    genericRules = AppendGeneric(all, null);
                    genericCss = all.ToString();
                }
                css.Append(genericCss);
                rules += genericRules;
            }
            foreach (var rule in genericWithExclusions)
            {
                if (!Skip(rule))
                {
                    css.Append(rule.Selector).Append(Hide);
                    rules++;
                }
            }
        }
        foreach (var key in keys)
        {
            if (specificHide || !specific.TryGetValue(key, out var list))
                continue;
            foreach (var rule in list)
            {
                if (!Skip(rule))
                {
                    css.Append(rule.Selector).Append(Hide); // each on its own: one bad selector costs only itself
                    rules++;
                }
            }
        }
        return rules > 0 ? (css.ToString(), rules) : null;
    }

    int AppendGeneric(StringBuilder css, HashSet<string>? excepted)
    {
        var rules = 0;
        var inGroup = 0;
        foreach (var selector in generic)
        {
            if (globalExceptions.Contains(selector) || excepted?.Contains(selector) == true)
                continue;
            if (inGroup > 0)
                css.Append(',');
            css.Append(selector);
            if (++inGroup == GroupSize)
            {
                css.Append(Hide);
                rules++;
                inGroup = 0;
            }
        }
        if (inGroup > 0)
        {
            css.Append(Hide);
            rules++;
        }
        return rules;
    }

    /// <summary>
    /// The names rules can use for a host: itself, each parent domain, and "label.*" entity
    /// names ("www.example.co.uk" → www.example.co.uk, www.*, example.co.uk, example.*, co.uk, ...).
    /// </summary>
    static HashSet<string> DomainKeys(string host)
    {
        var keys = new HashSet<string>();
        for (var h = host; h.Length > 0;)
        {
            keys.Add(h);
            var dot = h.IndexOf('.');
            if (dot < 0)
                break;
            keys.Add(h[..dot] + ".*");
            h = h[(dot + 1)..];
        }
        return keys;
    }
}
