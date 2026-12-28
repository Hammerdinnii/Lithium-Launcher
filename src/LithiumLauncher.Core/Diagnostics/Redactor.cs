using System.Text;
using System.Text.RegularExpressions;

namespace LithiumLauncher.Core.Diagnostics;

public sealed record RedactionContext
{
    public string UserName { get; init; } = "";

    public string MachineName { get; init; } = "";

    public string HomeDirectory { get; init; } = "";

    public IReadOnlyList<string> PhotonAppIds { get; init; } = [];

    public static RedactionContext FromEnvironment(IEnumerable<string> photonAppIds) => new()
    {
        UserName = Environment.UserName,
        MachineName = Environment.MachineName,
        HomeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        PhotonAppIds = photonAppIds.Where(id => id.Length > 0).ToArray()
    };
}

public sealed record RedactionResult(string Text, IReadOnlyDictionary<string, int> Counts);

public sealed class Redactor
{
    private const int MaxLineLength = 32 * 1024;
    private const string WithheldLine = "[LINE-WITHHELD]";
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled;

    private const string SensitiveKeys =
        "pass(?:word|wd|phrase)|pwd|secret|token|ticket|credential|api[ _-]?key|auth[ _-]?(?:key|code|data|session|value)"
        + "|(?:app|application)[ _-]?id[ _-]?(?:realtime|voice|chat|rt)?|(?:realtime|voice|chat)[ _-]?app[ _-]?id"
        + "|session[ _-]?(?:id|key)|device[ _-]?id|duid|hwid|platform[ _-]?(?:user[ _-]?)?id|steam[ _-]?(?:id|user|account)"
        + "|user[ _-]?name|account[ _-]?name|login|e-?mail|two[ _-]?factor|guard[ _-]?(?:code|data)|signature|nonce|cookie";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static readonly Rule[] GeneralRules =
    [
        new("tokens", @"eyJ[A-Za-z0-9_-]{4,}(?:\.[A-Za-z0-9_-]+){1,4}\.?", "[TOKEN]"),
        new("headers", @"\b((?:proxy-)?authorization|(?:set-)?cookie|x-[a-z0-9-]*(?:token|key|auth|ticket|signature)[a-z0-9-]*)(\\*[""']?\s*[:=]).*$", "$1$2 [REDACTED]"),
        new("headers", @"\b(bearer|basic|negotiate)\s+[A-Za-z0-9._~+/=-]{6,}", "$1 [REDACTED]"),
        new("url credentials", @"(://)[^/\s:@]+:[^/\s@]+@", "$1[REDACTED]@"),
        new("secrets", $@"(?<key>[a-z0-9_.-]*(?:{SensitiveKeys})[a-z0-9_.-]*\\*[""']?\s*[:=]\s*)(?:(?<quote>\\*[""'])(?!\[REDACTED\]).*?\k<quote>|(?!\\*[""']|\[)[^\s,;&}}\]""']+)", "${key}[REDACTED]"),
        new("Steam IDs", @"(?<![0-9])7656119[0-9]{10}(?![0-9])", "[STEAM-ID]"),
        new("Steam IDs", @"\bSTEAM_[0-5]:[01]:[0-9]+", "[STEAM-ID]"),
        new("Steam IDs", @"\[?\b[UGIMPCgTLca]:[0-5]:[0-9]{3,}(?::[0-9]+)?\]?", "[STEAM-ID]"),
        new("tickets", @"(?<![0-9a-f])(?:[0-9a-f]{2}[-: ]){24,}[0-9a-f]{2}(?![0-9a-f])", "[TICKET]"),
        new("tickets", @"(?<![0-9a-f])[0-9a-f]{80,}(?![0-9a-f])", "[TICKET]"),
        new("tickets", @"(?<![A-Za-z0-9+/_=-])[A-Za-z0-9+/_-]{100,}={0,2}", "[TICKET]"),
        new("identifiers", @"(?<![0-9a-f])[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}(?![0-9a-f])", "[ID]"),
        new("identifiers", @"(?<![0-9a-f])[0-9a-f]{32}(?![0-9a-f])", "[ID]"),
        new("emails", @"[a-z0-9._%+*-]+@[a-z0-9*-]+(?:\.[a-z0-9*-]+)+", "[EMAIL]"),
        new("user folders", @"([a-z]:(?:\\+|/+)(?:users|documents and settings)(?:\\+|/+))(?!\[USER\])[^\\/:*?""<>|\r\n]+", "$1[USER]"),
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
            }
        }

        var home = Path.TrimEndingDirectorySeparator(context.HomeDirectory);
        if (home.Length > 3)
        {
            var pattern = string.Join(@"(?:\\+|/+)", home.Split('\\', '/').Select(Regex.Escape));
            rules.Add(new Rule("user folders", pattern + @"(?![A-Za-z0-9_])", "[HOME]"));
        }

        AddName(rules, context.UserName, "[USER]");
        AddName(rules, context.MachineName, "[PC]");
        rules.AddRange(GeneralRules);
        _rules = [.. rules];
    }

    public RedactionResult Redact(string text)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var output = new StringBuilder(text.Length);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
            {
                output.Append('\n');
            }

            output.Append(RedactLine(lines[index], counts));
        }

        return new RedactionResult(output.ToString(), counts);
    }

    public bool IsClean(string text) => string.Equals(Redact(text).Text, text.ReplaceLineEndings("\n"), StringComparison.Ordinal);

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
            var matches = counts is null ? 0 : rule.Expression.Count(line);
            var replaced = rule.Expression.Replace(line, rule.Replacement);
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

    private static void AddName(List<Rule> rules, string name, string replacement)
    {
        if (name.Length >= 3)
        {
            rules.Add(new Rule("names", $"(?<![A-Za-z0-9]){Regex.Escape(name)}(?![A-Za-z0-9])", replacement));
        }
    }

    private sealed class Rule(string category, string pattern, string replacement)
    {
        public string Category { get; } = category;

        public string Replacement { get; } = replacement;

        public Regex Expression { get; } = new(pattern, Options, Timeout);
    }
}
