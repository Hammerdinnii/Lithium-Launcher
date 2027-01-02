using System.Globalization;
using System.Text.Json;
using static LithiumGameplay.JsonFields;

namespace LithiumGameplay;

public sealed record StaffTarget(string Username, int? AccountId = null);

public sealed record StaffItem(string Id, string Name, bool HasNumberId = false)
{
    public object ToJsonId() => HasNumberId && long.TryParse(Id, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : Id;
}

public sealed record SpotlightChoice(string Key, string Title);

public sealed record StaffServerStatus
{
    public int? Online { get; init; }

    public int? Accounts { get; init; }

    public string? Spotlight { get; init; }

    public bool? SignUpsPaused { get; init; }

    public bool? HasEmail { get; init; }

    public IReadOnlyList<SpotlightChoice> Activities { get; init; } = Array.Empty<SpotlightChoice>();
}

public sealed record HeldScores(int Total);

internal static class StaffReplies
{
    private const int MaxName = 64;
    private const int MaxTitle = 80;
    private const int MaxMessage = 200;
    private const int MaxId = 200;
    private const int MaxCapabilities = 128;

    public static StaffIdentity? ReadIdentity(JsonElement root, int accountId)
    {
        StaffRole? role = Get(root, "role") is { ValueKind: JsonValueKind.String } text
            ? text.GetString() switch
            {
                "player" => StaffRole.Player,
                "mod" => StaffRole.Mod,
                "admin" => StaffRole.Admin,
                _ => null
            }
            : null;
        var (isMod, isAdmin) = (ReadSwitch(root, "isMod"), ReadSwitch(root, "isAdmin"));
        var agrees = role switch
        {
            StaffRole.Player => isMod == false && isAdmin == false,
            StaffRole.Mod => isMod == true && isAdmin == false,
            StaffRole.Admin => isMod is not null && isAdmin == true,
            _ => false
        };
        if (!agrees || Get(root, "capabilities") is not { ValueKind: JsonValueKind.Array } capabilities || capabilities.GetArrayLength() > MaxCapabilities)
        {
            return null;
        }

        int? owner = null;
        if (Get(root, "accountId") is { ValueKind: not JsonValueKind.Null } given)
        {
            if (given.ValueKind != JsonValueKind.Number || !given.TryGetInt32(out var number) || number != accountId)
            {
                return null;
            }

            owner = number;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var capability in capabilities.EnumerateArray())
        {
            if (capability.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            names.Add(capability.GetString()!);
        }

        return new StaffIdentity(role!.Value, owner, ReadText(root, "username", MaxName), names);
    }

    public static StaffServerStatus ReadStatus(JsonElement root) => new()
    {
        Online = ReadCount(root, "onlinePlayers", "playersOnline", "online", "players.online"),
        Accounts = ReadCount(root, "totalAccounts", "accounts", "accounts.total", "players.registered"),
        Spotlight = ReadFirst(root, MaxTitle, "spotlight", "spotlight.title", "spotlight.activity", "spotlight.name"),
        SignUpsPaused = ReadFirstSwitch(root, "signupsPaused", "signUpsPaused", "signups.paused", "registration.paused", "registrationPaused"),
        HasEmail = ReadFirstSwitch(root, "emailConfigured", "email.configured", "mail.configured", "mailConfigured"),
        Activities = ReadList(Get(root, "activities"), ReadActivity)
    };

    public static IReadOnlyList<StaffTarget>? ReadPlayers(JsonElement root) => FindList(root, "players", "results", "items", "accounts") is { } list
        ? ReadList(list, player => StaffTargets.CleanName(ReadText(player, "username", MaxName)) is { } name ? new StaffTarget(name, ReadCount(player, "accountId", "id")) : null)
        : null;

    public static IReadOnlyList<StaffItem>? ReadItems(JsonElement root) => FindList(root, "items", "results") is { } list
        ? ReadList(list, item => ReadId(item) is { } id ? new StaffItem(id.Text, ReadFirst(item, MaxTitle, "name", "friendlyName", "displayName", "title") ?? GameText.Clean(id.Text, MaxTitle) ?? "Unnamed item", id.IsNumber) : null)
        : null;

    public static HeldScores? ReadHeldScores(JsonElement root) => ReadCount(root, "total") is { } total ? new HeldScores(total) : null;

    public static string? ReadMessage(JsonElement? root) => ReadText(root, "message", MaxMessage);

    private static SpotlightChoice? ReadActivity(JsonElement element) => ReadText(element, "key", MaxName) is { } key
        ? new SpotlightChoice(key, ReadText(element, "title", MaxTitle) ?? key)
        : null;

    private static (string Text, bool IsNumber)? ReadId(JsonElement item)
    {
        foreach (var name in new[] { "itemId", "id" })
        {
            switch (Get(item, name))
            {
                case { ValueKind: JsonValueKind.Number } number when number.TryGetInt64(out var value):
                    return (value.ToString(CultureInfo.InvariantCulture), true);
                case { ValueKind: JsonValueKind.String } text when text.GetString() is { Length: > 0 and <= MaxId } value && !value.Any(char.IsControl):
                    return (value, false);
            }
        }

        return null;
    }

    private static JsonElement? FindList(JsonElement root, params string[] names) => root.ValueKind == JsonValueKind.Array
        ? root
        : names.Select(name => Get(root, name)).FirstOrDefault(list => list is { ValueKind: JsonValueKind.Array });

    private static int? ReadCount(JsonElement root, params string[] paths) => paths
        .Select(path => Follow(root, path, out var name) is { } parent && ReadNumber(parent, name) is >= 0 and <= int.MaxValue and { } count ? (int?)count : null)
        .FirstOrDefault(count => count is not null);

    private static string? ReadFirst(JsonElement root, int maxLength, params string[] paths) => paths
        .Select(path => ReadText(Follow(root, path, out var name), name, maxLength))
        .FirstOrDefault(text => text is not null);

    private static bool? ReadFirstSwitch(JsonElement root, params string[] paths) => paths
        .Select(path => ReadSwitch(Follow(root, path, out var name), name))
        .FirstOrDefault(value => value is not null);

    private static bool? ReadSwitch(JsonElement? element, string name) => Get(element, name)?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };

    private static JsonElement? Follow(JsonElement root, string path, out string name)
    {
        var dot = path.IndexOf('.');
        name = path[(dot + 1)..];
        return dot < 0 ? root : Get(root, path[..dot]);
    }
}
