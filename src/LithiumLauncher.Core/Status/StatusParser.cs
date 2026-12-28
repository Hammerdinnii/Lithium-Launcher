using System.Globalization;
using System.Text.Json;

namespace LithiumLauncher.Core.Status;

public static class StatusParser
{
    private const int MaxTextLength = 280;

    private const int MaxChallengeGoals = 5;

    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 16 };

    public static ServerStatus ParseStatus(ReadOnlyMemory<byte> utf8Json)
    {
        using var document = JsonDocument.Parse(utf8Json, Options);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || ReadState(root) is not { } state)
        {
            throw new JsonException("The status response does not say whether the server is online.");
        }

        return new ServerStatus
        {
            State = state,
            Message = ReadText(root, "message") ?? (state == ServerState.Degraded ? ReadText(root, "summary") : null),
            PlayersOnline = ReadCount(root, "playersOnline") ?? ReadNestedCount(root, "players", "online"),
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

    private static ServerState? ReadState(JsonElement root)
    {
        if (Find(root, "maintenance") is { ValueKind: JsonValueKind.True })
        {
            return ServerState.Maintenance;
        }

        return Find(root, "online") switch
        {
            { ValueKind: JsonValueKind.True } => ServerState.Online,
            { ValueKind: JsonValueKind.False } => ServerState.Offline,
            null => ReadText(root, "status")?.ToLowerInvariant() switch
            {
                "ok" => ServerState.Online,
                "degraded" => ServerState.Degraded,
                _ => null
            },
            _ => null
        };
    }

    private static WeeklyChallenge? ReadChallenge(JsonElement root)
    {
        if (Find(root, "weeklyChallenge") is { ValueKind: JsonValueKind.Object } challenge
            && ReadText(challenge, "title") is { } title)
        {
            return new WeeklyChallenge(
                title,
                ReadText(challenge, "description"),
                ReadText(challenge, "reward"),
                ReadDate(challenge, "endsAt"));
        }

        if (Find(root, "weekly") is { ValueKind: JsonValueKind.Object } weekly
            && ReadText(weekly, "theme") is { } theme)
        {
            return new WeeklyChallenge(
                theme,
                ReadLines(weekly, "challenges"),
                ReadText(weekly, "reward"),
                ReadDate(weekly, "endsAt"));
        }

        return null;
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

    private static int? ReadNestedCount(JsonElement element, string parent, string name) =>
        Find(element, parent) is { ValueKind: JsonValueKind.Object } value ? ReadCount(value, name) : null;

    private static string? ReadLines(JsonElement element, string name)
    {
        if (Find(element, name) is not { ValueKind: JsonValueKind.Array } values)
        {
            return null;
        }

        var lines = values.EnumerateArray()
            .Select(value => value.ValueKind == JsonValueKind.String ? Clean(value.GetString()) : null)
            .OfType<string>()
            .Take(MaxChallengeGoals)
            .ToList();
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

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
