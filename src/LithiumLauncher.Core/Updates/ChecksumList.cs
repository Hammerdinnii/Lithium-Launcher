using System.Text.RegularExpressions;
using LithiumLauncher.Core.Components;

namespace LithiumLauncher.Core.Updates;

public static partial class ChecksumList
{
    public static string? Find(string content, string fileName)
    {
        var hashes = ReadLines(content)
            .Select(line => EntryPattern().Match(line))
            .Where(match => match.Success && string.Equals(match.Groups["name"].Value, fileName, StringComparison.OrdinalIgnoreCase))
            .Select(match => match.Groups["hash"].Value);
        return Choose(hashes);
    }

    public static string? FindSingle(string content, string fileName) =>
        Find(content, fileName) ?? (ReadLines(content).ToArray() is [var only] ? Choose([only]) : null);

    private static string? Choose(IEnumerable<string> hashes) =>
        hashes.Select(hash => hash.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToArray() is [var hash] && Sha256Hash.IsPinned(hash) ? hash : null;

    private static IEnumerable<string> ReadLines(string content) =>
        content.TrimStart('\uFEFF').Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [GeneratedRegex(@"\A(?<hash>[0-9A-Fa-f]{64})[ \t]+\*?(?:\./)?(?<name>[^\s*].*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EntryPattern();
}
