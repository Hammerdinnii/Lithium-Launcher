using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LithiumLauncher.Core.Diagnostics;

public sealed record RedactionContext
{
    public string UserName { get; init; } = "";

    public string MachineName { get; init; } = "";

    public string HomeDirectory { get; init; } = "";

    public IReadOnlyList<string> SteamNames { get; init; } = [];

    public IReadOnlyList<string> PhotonAppIds { get; init; } = [];

    public IReadOnlyList<string> ServerAddresses { get; init; } = [];

    public static RedactionContext FromEnvironment(IEnumerable<string> photonAppIds, IEnumerable<string>? serverAddresses = null) => new()
    {
        UserName = Environment.UserName,
        MachineName = Environment.MachineName,
        HomeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        PhotonAppIds = photonAppIds.Where(id => id.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        ServerAddresses = (serverAddresses ?? []).Where(address => address.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
    };
}

public sealed record RedactionResult(string Text, IReadOnlyDictionary<string, int> Counts);

public sealed class Redactor
{
    private const int MaxLineLength = 32 * 1024;
    private const string WithheldLine = "[LINE-WITHHELD]";
    private const int LinesPerWorker = 512;
    private const string Separator = @"(?:\\+|/+|%5C|%2F)+";
    private const string WordStart = "(?:(?<=%[0-9A-F]{2})|(?<![A-Za-z0-9]))";
    private const string HostStart = "(?:(?<=%[0-9A-F]{2})|(?<![A-Za-z0-9.-]))";
    private const string Percent = "%(?:25)*";
    private const string Quote = @"\\*(?:[""']|u002[27])";
    private const string WebQuote = $"(?:(?:{Percent}5C)*{Percent}2[27]|(?:{Percent}5C)+u002[27])";
    private const string WebSpace = $@"(?:\+|{Percent}(?:20|09))*";
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled;

    private const string SensitiveKeys =
        "pass(?:word|wd|phrase)|pwd|secret|token|ticket|credential|api[ _-]?key|auth[ _-]?(?:key|code|data|session|value)"
        + "|(?:app|application)[ _-]?id[ _-]?(?:realtime|voice|chat|rt)?|(?:realtime|voice|chat)[ _-]?app[ _-]?id"
        + "|session[ _-]?(?:id|key)|device[ _-]?id|duid|hwid|platform[ _-]?(?:auth|(?:user[ _-]?)?id)|steam[ _-]?(?:id|user|account)"
        + "|(?:user|account|player|display|nick|room)[ _-]?name|login|e-?mail|two[ _-]?factor|guard[ _-]?(?:code|data)|signature|nonce|cookie";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static readonly Rule[] GeneralRules =
    [
        new("game settings", @"(\[DUID-PROBE\] (?:get|set|del) [^=]{1,200} = )(?!""""$|""<deleted>""$|\[REDACTED\]$).+$", "$1[REDACTED]", needs: ["[DUID-PROBE]"]),
        new("names", @"(@|%40)[a-z0-9_.-]{2,}(?='s\b|%27s\b)", "$1[PLAYER]", needs: ["'s", "%27s"]),
        new("tokens", @"eyJ[A-Za-z0-9_-]{4,}(?:\.[A-Za-z0-9_-]+){1,4}\.?", "[TOKEN]"),
        new("headers", @"\b((?:proxy-)?authorization|(?:set-)?cookie|x-[a-z0-9-]*(?:token|key|auth|ticket|signature)[a-z0-9-]*)(\\*[""']?\s*[:=]).*$", "$1$2 [REDACTED]"),
        new("headers", @"\b(bearer|basic|negotiate)\s+[A-Za-z0-9._~+/=-]{6,}", "$1 [REDACTED]"),
        new("url credentials", @"(://)[^/\s:@]+:[^/\s@]+@", "$1[REDACTED]@"),
        new("secrets", $@"(?<key>(?:{SensitiveKeys})[a-z0-9_.-]*(?:{Quote}|\\*)\s*[:=]\s*)(?:(?<quote>{Quote})(?!\[REDACTED\])(?:(?!(?<!\\)\k<quote>).)*(?:\k<quote>)?|(?!{Quote}|\[)[^\s,;&}}\]""']+)", "${key}[REDACTED]"),
        new("secrets", $@"(?<key>(?:{SensitiveKeys})[a-z0-9_.-]*{WebSpace}(?:{WebQuote}{WebSpace})?(?<depth>{Percent})(?:3A|3D){WebSpace})(?:(?<=3A{WebSpace})(?<quote>{WebQuote})(?!\[REDACTED\])(?:(?!(?<!5C)\k<quote>)[^\s&""'])+|(?!(?<=3A{WebSpace}){WebQuote}|\[)(?:(?!\k<depth>26)[^\s,;&}}\]""'])+)", "${key}${quote}[REDACTED]", needs: ["%"]),
        new("Steam IDs", @"(?<![0-9])7656119[0-9]{10}(?![0-9])", "[STEAM-ID]"),
        new("Steam IDs", @"\bSTEAM_[0-5]:[01]:[0-9]+", "[STEAM-ID]"),
        new("Steam IDs", @"\[?\b[UGIMPCgTLca]:[0-5]:[0-9]{3,}(?::[0-9]+)?\]?", "[STEAM-ID]"),
        new("tickets", @"(?<![0-9a-f])(?:[0-9a-f]{2}[-: ]){24,}[0-9a-f]{2}(?![0-9a-f])", "[TICKET]"),
        new("tickets", @"(?<![0-9a-f])[0-9a-f]{80,}(?![0-9a-f])", "[TICKET]"),
        new("tickets", @"(?<![A-Za-z0-9+/_=-])[A-Za-z0-9+/_-]{100,}={0,2}", "[TICKET]"),
        new("identifiers", @"(?<![0-9a-f])[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}(?![0-9a-f])", "[ID]"),
        new("identifiers", @"(?<![0-9a-f])[0-9a-f]{32}(?![0-9a-f])", "[ID]"),
        new("emails", @"[a-z0-9._%+*-]+(?:@|%40)[a-z0-9*-]+(?:\.[a-z0-9*-]+)+", "[EMAIL]", needs: ["@", "%40"]),
        new("user folders", $@"([a-z](?::|%3A){Separator}(?:users|home|documents(?: |%20)and(?: |%20)settings){Separator})(?!\[USER\])(?:(?!%5C|%2F)[^\\/:*?""<>|\r\n])+", "$1[USER]"),
        new("company names", @"(\bOneDrive - )(?!\[ORG\])(?:(?!%5C|%2F)[^\\/:*?""<>|\r\n])+", "$1[ORG]"),
        new("user folders", @"((?:^|[^a-z0-9.])/(?:home|users)/)(?!\[USER\])[^/\s:""']+", "$1[USER]"),
        new("IP addresses", @"(?<![0-9.a-z])(?!127\.|0\.0\.0\.0)(?:(?:25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])\.){3}(?:25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9][0-9]?)(?![0-9.])", "[IP]"),
        new("IP addresses", @"(?<![0-9a-f:])(?:[0-9a-f]{1,4}:){4,7}[0-9a-f]{1,4}(?![0-9a-f:])", "[IP]")
    ];

    private readonly Rule[] _rules;

    public Redactor(RedactionContext context)
    {
        var rules = new List<Rule>();
        foreach (var id in context.PhotonAppIds.Where(id => id.Length >= 8))
        {
            rules.Add(new Rule("Photon keys", Regex.Escape(id), "[PHOTON-KEY]"));
            if (Guid.TryParse(id, out var guid))
            {
                rules.Add(new Rule("Photon keys", guid.ToString("N"), "[PHOTON-KEY]"));
                rules.Add(new Rule("Photon keys", guid.ToString("D"), "[PHOTON-KEY]"));
                rules.Add(new Rule("Photon keys", $"(?<![0-9a-z]){guid.ToString("N")[..8]}[0-9a-f-]*", "[PHOTON-KEY]"));
            }
        }

        var home = Path.TrimEndingDirectorySeparator(context.HomeDirectory);
        if (home.Length > 3)
        {
            var parts = home.Split('\\', '/').Select(part => part.EndsWith(':') ? $"{Regex.Escape(part[..^1])}(?::|%3A)" : AnyForm(part));
            rules.Add(new Rule("user folders", $"{string.Join(Separator, parts)}(?![A-Za-z0-9_])", "[HOME]", keepPlaceholders: true));
        }

        foreach (var host in context.ServerAddresses.Select(FindHost).OfType<string>())
        {
            rules.Add(new Rule("server addresses", $@"{HostStart}(?:[a-z0-9-]+\.)*{Regex.Escape(host)}(?![A-Za-z0-9-])", "[SERVER]", keepPlaceholders: true));
        }

        AddName(rules, context.UserName, "[USER]");
        AddName(rules, context.MachineName, "[PC]");
        foreach (var name in context.SteamNames)
        {
            AddName(rules, name, "[STEAM-NAME]");
        }

        rules.AddRange(GeneralRules);
        _rules = [.. rules];
    }

    public RedactionResult Redact(string text)
    {
        var totals = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        if (lines.Length <= LinesPerWorker)
        {
            RedactLines(lines, 0, lines.Length, totals);
        }
        else
        {
            Parallel.ForEach(Partitioner.Create(0, lines.Length, LinesPerWorker), range =>
            {
                var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
                RedactLines(lines, range.Item1, range.Item2, counts);
                lock (totals)
                {
                    foreach (var (category, count) in counts)
                    {
                        totals[category] = totals.GetValueOrDefault(category) + count;
                    }
                }
            });
        }

        return new RedactionResult(string.Join('\n', lines), totals);
    }

    public bool IsClean(string text) => string.Equals(Redact(text).Text, text.ReplaceLineEndings("\n"), StringComparison.Ordinal);

    private void RedactLines(string[] lines, int start, int end, SortedDictionary<string, int> counts)
    {
        for (var index = start; index < end; index++)
        {
            lines[index] = RedactLine(lines[index], counts);
        }
    }

    private string RedactLine(string line, SortedDictionary<string, int> counts)
    {
        if (line.Length == 0)
        {
            return line;
        }

        if (line.Length > MaxLineLength)
        {
            return Withhold(counts);
        }

        try
        {
            var redacted = Apply(line, counts);
            return Apply(redacted, null) == redacted ? redacted : Withhold(counts);
        }
        catch (RegexMatchTimeoutException)
        {
            return Withhold(counts);
        }
    }

    private string Apply(string line, SortedDictionary<string, int>? counts)
    {
        foreach (var rule in _rules)
        {
            var (replaced, matches) = rule.Apply(line);
            if (counts is not null && replaced != line)
            {
                counts[rule.Category] = counts.GetValueOrDefault(rule.Category) + matches;
            }

            line = replaced;
        }

        return line;
    }

    private static string Withhold(SortedDictionary<string, int> counts)
    {
        counts["withheld lines"] = counts.GetValueOrDefault("withheld lines") + 1;
        return WithheldLine;
    }

    private static string? FindHost(string address)
    {
        var host = Uri.TryCreate(address.Contains("://", StringComparison.Ordinal) ? address : $"https://{address}", UriKind.Absolute, out var uri)
            ? uri.IdnHost
            : null;
        return host is { Length: >= 4 } && uri is { IsLoopback: false, HostNameType: UriHostNameType.Dns } ? host : null;
    }

    private static void AddName(List<Rule> rules, string name, string replacement)
    {
        if (name.Length >= 3)
        {
            rules.Add(new Rule("names", $"{WordStart}{AnyForm(name)}(?![A-Za-z0-9])", replacement, keepPlaceholders: true));
        }
    }

    private static string AnyForm(string text)
    {
        var forms = new[] { text, Uri.EscapeDataString(text), text.Replace(' ', '+'), JsonEncodedText.Encode(text).ToString() };
        return $"(?:{string.Join('|', forms.Distinct(StringComparer.Ordinal).Select(Regex.Escape))})";
    }

    private sealed class Rule(string category, string pattern, string replacement, bool keepPlaceholders = false, string[]? needs = null)
    {
        private const string Placeholder =
            @"(?<placeholder>\[(?:HOME|USER|PC|SERVER|STEAM-NAME|STEAM-ID|PHOTON-KEY|PLAYER|TOKEN|REDACTED|TICKET|ID|EMAIL|ORG|IP|LINE-WITHHELD)\])";

        private readonly Regex _expression = new(keepPlaceholders ? $"(?-i:{Placeholder})|{pattern}" : pattern, Options, Timeout);

        public string Category { get; } = category;

        public (string Text, int Matches) Apply(string line)
        {
            if (needs is not null && !needs.Any(text => line.Contains(text, StringComparison.OrdinalIgnoreCase)))
            {
                return (line, 0);
            }

            var matches = 0;
            var text = _expression.Replace(line, match =>
            {
                if (match.Groups["placeholder"].Success)
                {
                    return match.Value;
                }

                matches++;
                return keepPlaceholders ? replacement : match.Result(replacement);
            });
            return (text, matches);
        }
    }
}
