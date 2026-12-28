using System.Globalization;
using System.Text.Json;

namespace LithiumLauncher.Core.Status;

public static class StatusParser
{
    private const int MaxTextLength = 280;

    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 16 };

    public static ServerStatus ParseStatus(ReadOnlyMemory<byte> utf8Json)
    {
        using var document = JsonDocument.Parse(utf8Json, Options);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || Find(root, "online") is not { ValueKind: JsonValueKind.True or JsonValueKind.False } online)
        {
            throw new JsonException("The status response has no 'online' value.");
        }

        return new ServerStatus
        {
            State = ReadState(root, online.GetBoolean()),
            Message = ReadText(root, "message"),
            PlayersOnline = ReadCount(root, "playersOnline"),
            PlayersMax = ReadCount(root, "playersMax"),
            WeeklyChallenge = ReadChallenge(root)
        };
    }

    public static bool ParseHealth(ReadOnlyMemory<byte> utf8Json)
    {
        try
        {
            using var document = JsonDocument.Parse(utf8Json, Options);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && ReadText(document.RootElement, "status")?.ToLowerInvariant() is "ok" or "healthy";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static ServerState ReadState(JsonElement root, bool online)
    {
        if (Find(root, "maintenance") is { ValueKind: JsonValueKind.True })
        {
            return ServerState.Maintenance;
        }

        return online ? ServerState.Online : ServerState.Offline;
    }

    private static WeeklyChallenge? ReadChallenge(JsonElement root)
    {
        if (Find(root, "weeklyChallenge") is not { ValueKind: JsonValueKind.Object } challenge
            || ReadText(challenge, "title") is not { } title)
        {
            return null;
        }

        return new WeeklyChallenge(
            title,
            ReadText(challenge, "description"),
            ReadText(challenge, "reward"),
            ReadDate(challenge, "endsAt"));
    }

    private static JsonElement? Find(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static string? ReadText(JsonElement element, string name) =>
        Find(element, name) is { ValueKind: JsonValueKind.String } value ? Clean(value.GetString()) : null;

    private static int? ReadCount(JsonElement element, string name) =>
        Find(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) && number >= 0
            ? number
            : null;

    private static DateTimeOffset? ReadDate(JsonElement element, string name) =>
        ReadText(element, name) is { } text
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : null;

    private static string? Clean(string? text)
    {
        var visible = string.Concat((text ?? "").Select(character => char.IsControl(character) ? ' ' : character)).Trim();
        if (visible.Length == 0)
        {
            return null;
        }

        return visible.Length <= MaxTextLength ? visible : visible[..(MaxTextLength - 1)] + "…";
    }
}
