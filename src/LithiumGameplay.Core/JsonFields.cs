using System.Globalization;
using System.Text.Json;

namespace LithiumGameplay;

internal static class JsonFields
{
    public const int MaxItems = 64;

    public static readonly JsonDocumentOptions Options = new() { MaxDepth = 32 };

    public static T[] ReadList<T>(JsonElement? element, Func<JsonElement, T?> read)
        where T : class => element is { ValueKind: JsonValueKind.Array } values
            ? values.EnumerateArray().Take(MaxItems).Select(read).OfType<T>().ToArray()
            : Array.Empty<T>();

    public static JsonElement[] ReadList(JsonElement? element, Func<JsonElement, JsonElement> read) =>
        element is { ValueKind: JsonValueKind.Array } values ? values.EnumerateArray().Take(MaxItems).Select(read).ToArray() : Array.Empty<JsonElement>();

    public static JsonElement? Get(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var found) ? found : null;

    public static bool ReadFlag(JsonElement? element, string name) => Get(element, name) is { ValueKind: JsonValueKind.True };

    public static double? ReadNumber(JsonElement? element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : null;

    public static string? ReadText(JsonElement? element, string name, int maxLength)
    {
        if (Get(element, name) is not { ValueKind: JsonValueKind.String } value)
        {
            return null;
        }

        try
        {
            return GameText.Clean(value.GetString(), maxLength);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public static DateTimeOffset? ReadDate(JsonElement? element, string name) =>
        DateTimeOffset.TryParse(ReadText(element, name, 40), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;
}
