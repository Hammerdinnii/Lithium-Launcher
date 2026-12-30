using System.Globalization;
using System.Text.Json;

namespace LithiumLauncher.Core;

public static class PlainText
{
    private const char ZeroWidthJoiner = '\u200D';

    public static string? Clean(string? text, int maxLength)
    {
        var visible = string.Join(' ', string
            .Concat((text ?? "").Where(IsAllowed).Select(character => char.IsControl(character) ? ' ' : character))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (visible.Length == 0)
        {
            return null;
        }

        if (visible.Length <= maxLength)
        {
            return visible;
        }

        var end = maxLength - 1;
        return visible[..(char.IsHighSurrogate(visible[end - 1]) ? end - 1 : end)].TrimEnd() + "…";
    }

    public static string? Read(JsonElement value)
    {
        try
        {
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static bool IsAllowed(char character) =>
        character == ZeroWidthJoiner
        || char.GetUnicodeCategory(character) is not (UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
}
