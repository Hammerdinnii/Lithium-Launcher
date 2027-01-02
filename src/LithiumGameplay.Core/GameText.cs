using System.Globalization;

namespace LithiumGameplay;

public static class GameText
{
    public static string? Clean(string? text, int maxLength)
    {
        var visible = string.Join(' ', string
            .Concat((text ?? "").Where(IsVisible).Select(character => char.IsControl(character) ? ' ' : character))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (visible.Length <= maxLength)
        {
            return visible.Length == 0 ? null : visible;
        }

        var end = maxLength - 1;
        return visible[..(char.IsHighSurrogate(visible[end - 1]) ? end - 1 : end)].TrimEnd() + "…";
    }

    public static string Clock(TimeSpan time)
    {
        var tenths = (long)Math.Floor(Math.Max(0, time.TotalMilliseconds) / 100);
        var (hours, minutes, seconds) = (tenths / 36000, tenths / 600 % 60, tenths / 10 % 60);
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}.{tenths % 10}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes}:{seconds:00}.{tenths % 10}");
    }

    public static string LongClock(TimeSpan time) => time < TimeSpan.FromMinutes(10) ? $"0{Clock(time)}" : Clock(time);

    public static string ShortClock(TimeSpan time) => Clock(time)[..^2];

    private static bool IsVisible(char character) =>
        char.GetUnicodeCategory(character) is not (UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
}
