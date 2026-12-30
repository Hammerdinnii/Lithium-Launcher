using System.Globalization;
using System.Text.RegularExpressions;

namespace LithiumLauncher.Core;

public sealed partial class LauncherVersion : IComparable<LauncherVersion>
{
    private readonly int[] _numbers;
    private readonly string[] _preview;

    private LauncherVersion(int[] numbers, string[] preview)
    {
        _numbers = numbers;
        _preview = preview;
    }

    public static LauncherVersion? TryParse(string? text)
    {
        if (text is null || Pattern().Match(text.Trim()) is not { Success: true } match)
        {
            return null;
        }

        var numbers = new[] { "major", "minor", "patch" }
            .Select(name => match.Groups[name].Success ? int.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture) : 0)
            .ToArray();
        var preview = match.Groups["preview"].Success ? match.Groups["preview"].Value.Split('.') : [];
        return new LauncherVersion(numbers, preview);
    }

    public int CompareTo(LauncherVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        for (var index = 0; index < _numbers.Length; index++)
        {
            if (_numbers[index].CompareTo(other._numbers[index]) is not 0 and var order)
            {
                return order;
            }
        }

        if (_preview.Length == 0 || other._preview.Length == 0)
        {
            return other._preview.Length.CompareTo(_preview.Length);
        }

        return _preview.Zip(other._preview, ComparePart).FirstOrDefault(order => order != 0) is not 0 and var difference
            ? difference
            : _preview.Length.CompareTo(other._preview.Length);
    }

    public override string ToString() =>
        string.Join('.', _numbers) + (_preview.Length == 0 ? "" : $"-{string.Join('.', _preview)}");

    private static int ComparePart(string left, string right)
    {
        var leftIsNumber = int.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
        var rightIsNumber = int.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);
        return (leftIsNumber, rightIsNumber) switch
        {
            (true, true) => leftNumber.CompareTo(rightNumber),
            (true, false) => -1,
            (false, true) => 1,
            _ => string.CompareOrdinal(left, right)
        };
    }

    [GeneratedRegex(
        @"^v?(?<major>[0-9]{1,6})\.(?<minor>[0-9]{1,6})(?:\.(?<patch>[0-9]{1,6}))?(?:-(?<preview>[0-9A-Za-z-]{1,20}(?:\.[0-9A-Za-z-]{1,20}){0,4}))?(?:\+[0-9A-Za-z.-]{1,60})?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();
}

public sealed record UpdateAdvice(string Version, bool IsRequired)
{
    public static UpdateAdvice? Find(string current, string? latest, string? minimum)
    {
        if (LauncherVersion.TryParse(current) is not { } mine)
        {
            return null;
        }

        var newest = LauncherVersion.TryParse(latest);
        var oldest = LauncherVersion.TryParse(minimum);
        if (oldest is not null && oldest.CompareTo(mine) > 0)
        {
            return new UpdateAdvice((newest is not null && newest.CompareTo(oldest) > 0 ? newest : oldest).ToString(), IsRequired: true);
        }

        return newest is not null && newest.CompareTo(mine) > 0 ? new UpdateAdvice(newest.ToString(), IsRequired: false) : null;
    }
}
