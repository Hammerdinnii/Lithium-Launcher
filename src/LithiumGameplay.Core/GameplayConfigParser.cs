using System.Globalization;
using System.Text.Json;

namespace LithiumGameplay;

public static class GameplayConfigParser
{
    private const int MaxItems = 64;
    private const int MaxParameters = 32;
    private const int MaxTitle = 120;
    private const int MaxText = 400;
    private const int MaxUrl = 500;
    private const int MaxMultiplier = 100;

    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 32 };

    public static GameplayConfig Parse(ReadOnlyMemory<byte> utf8Json)
    {
        using var document = JsonDocument.Parse(utf8Json, Options);
        var root = document.RootElement;
        if (ReadNumber(root, "schemaVersion") is not GameplayConfig.SupportedSchemaVersion)
        {
            throw new JsonException("The gameplay config has a version this add-on does not know.");
        }

        var modifiers = Get(root, "modifiers");
        var competitive = Get(root, "competitive");
        return new GameplayConfig
        {
            DoubleTokens = ReadFlag(modifiers, "doubleTokens"),
            ExtremeQuestWeekend = ReadFlag(modifiers, "extremeQuestWeekend"),
            Spotlight = ReadSpotlight(root),
            Season = ReadSeason(Get(competitive, "season")),
            Headline = ReadNews(Get(Get(root, "news"), "headline")),
            ActiveEvents = ReadList(Get(Get(root, "events"), "active"), ReadEvent),
            Mutators = ReadList(Get(root, "mutators"), ReadMutator),
            RankedRooms = ReadList(Get(competitive, "modes"), mode => mode)
                .SelectMany(mode => ReadList(Get(mode, "rooms"), room => ReadRankedRoom(ReadText(mode, "title", MaxTitle), room)))
                .ToArray()
        };
    }

    private static Mutator? ReadMutator(JsonElement element)
    {
        var id = ReadText(element, "id", MaxTitle);
        var room = CurrentRoom.Create(ReadNumber(element, "roomId")?.ToString("0", CultureInfo.InvariantCulture), ReadText(element, "roomName", MaxTitle));
        if (id is null || room is null)
        {
            return null;
        }

        var kind = ReadText(element, "kind", MaxTitle) switch
        {
            "extreme" => MutatorKind.Extreme,
            "ranked" => MutatorKind.Ranked,
            _ => MutatorKind.Unknown
        };
        return new Mutator(
            id,
            ReadText(element, "title", MaxTitle) ?? id,
            ReadText(element, "description", MaxText),
            room.Id,
            room.Name,
            kind,
            ReadFlag(element, "enabled"),
            ReadParameters(Get(element, "parameters")));
    }

    private static Dictionary<string, MutatorParameter> ReadParameters(JsonElement? element)
    {
        var parameters = new Dictionary<string, MutatorParameter>(StringComparer.Ordinal);
        if (element is not { ValueKind: JsonValueKind.Object } values)
        {
            return parameters;
        }

        foreach (var property in values.EnumerateObject().Take(MaxParameters))
        {
            var isInteger = ReadText(property.Value, "type", MaxTitle) switch
            {
                "integer" => true,
                "number" => false,
                _ => (bool?)null
            };
            if (isInteger is { } whole
                && ReadNumber(property.Value, "default") is { } standard
                && ReadNumber(property.Value, "min") is { } min
                && ReadNumber(property.Value, "max") is { } max
                && MutatorParameter.Create(whole, standard, min, max) is { } parameter)
            {
                parameters[property.Name] = parameter;
            }
        }

        return parameters;
    }

    private static RankedRoom? ReadRankedRoom(string? mode, JsonElement element)
    {
        var room = CurrentRoom.Create(ReadNumber(element, "roomId")?.ToString("0", CultureInfo.InvariantCulture), ReadText(element, "roomName", MaxTitle));
        return mode is null || room is null
            ? null
            : new RankedRoom(mode, room.Id, room.Name, ReadNumber(element, "parSeconds") is > 0 and <= 86400 and { } par ? TimeSpan.FromSeconds(par) : null);
    }

    private static LiveEvent? ReadEvent(JsonElement element) => ReadText(element, "title", MaxTitle) is { } title
        ? new LiveEvent(title, ReadText(element, "description", MaxText), ReadDate(element, "endsAt"))
        : null;

    private static Season? ReadSeason(JsonElement? element) => ReadText(element, "id", 20) is { } id
        ? new Season(id, ReadDate(element, "endsAt"))
        : null;

    private static NewsPost? ReadNews(JsonElement? element) => ReadText(element, "title", MaxTitle) is { } title
        ? new NewsPost(title, ReadText(element, "summary", MaxText), ReadText(element, "moreInfoUrl", MaxUrl))
        : null;

    private static string? ReadSpotlight(JsonElement root)
    {
        var spotlight = Get(root, "spotlight");
        var title = ReadText(root, "spotlight", MaxTitle)
            ?? new[] { "title", "roomName", "name" }.Select(name => ReadText(spotlight, name, MaxTitle)).FirstOrDefault(text => text is not null);
        return title is not null && ReadNumber(spotlight, "multiplier") is > 1 and <= MaxMultiplier and { } multiplier
            ? string.Create(CultureInfo.InvariantCulture, $"{title} {multiplier:0.##}×")
            : title;
    }

    private static T[] ReadList<T>(JsonElement? element, Func<JsonElement, T?> read)
        where T : class => element is { ValueKind: JsonValueKind.Array } values
            ? values.EnumerateArray().Take(MaxItems).Select(read).OfType<T>().ToArray()
            : Array.Empty<T>();

    private static JsonElement[] ReadList(JsonElement? element, Func<JsonElement, JsonElement> read) =>
        element is { ValueKind: JsonValueKind.Array } values ? values.EnumerateArray().Take(MaxItems).Select(read).ToArray() : Array.Empty<JsonElement>();

    private static JsonElement? Get(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var found) ? found : null;

    private static bool ReadFlag(JsonElement? element, string name) => Get(element, name) is { ValueKind: JsonValueKind.True };

    private static double? ReadNumber(JsonElement? element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : null;

    private static string? ReadText(JsonElement? element, string name, int maxLength)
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

    private static DateTimeOffset? ReadDate(JsonElement? element, string name) =>
        DateTimeOffset.TryParse(ReadText(element, name, 40), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;
}
