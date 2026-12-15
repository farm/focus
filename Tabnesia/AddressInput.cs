using System.Text.RegularExpressions;

namespace Tabnesia;

/// <summary>Turns address bar text into a URL to load: either the address itself or a Google search.</summary>
static partial class AddressInput
{
    const string SearchUrl = "https://www.google.com/search?q=";

    // Schemes typed by the user that are loaded as-is.
    [GeneratedRegex(@"^(https?|about|data|view-source):", RegexOptions.IgnoreCase)]
    private static partial Regex KnownScheme();

    // localhost, IPv4, [IPv6], or dotted host with an alphabetic (or punycode) TLD,
    // optionally followed by :port and a path/query/fragment.
    [GeneratedRegex(
        @"^(?<host>localhost|(\d{1,3}\.){3}\d{1,3}|\[[0-9a-f:.]+\]|([\p{L}\p{N}_-]+\.)+(\p{L}{2,}|xn--[a-z0-9-]+))(:\d{1,5})?([/?#].*)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex HostLike();

    [GeneratedRegex(@"^(localhost|(\d{1,3}\.){3}\d{1,3}|\[[0-9a-f:.]+\])$", RegexOptions.IgnoreCase)]
    private static partial Regex LocalOrIp();

    /// <summary>Returns the URL to load, or an empty string when there is nothing to do.</summary>
    public static string ToUrl(string? input)
    {
        var text = input?.Trim() ?? "";
        if (text.Length == 0)
            return "";

        if (!text.Any(char.IsWhiteSpace))
        {
            if (KnownScheme().IsMatch(text))
                return text;

            var match = HostLike().Match(text);
            if (match.Success)
            {
                // Plain-http default for local/dev hosts and bare IPs, https elsewhere.
                var scheme = LocalOrIp().IsMatch(match.Groups["host"].Value) ? "http://" : "https://";
                return scheme + text;
            }
        }

        return SearchUrl + Uri.EscapeDataString(text);
    }
}
