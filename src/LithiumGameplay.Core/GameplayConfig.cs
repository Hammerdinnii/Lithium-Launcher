namespace LithiumGameplay;

public enum MutatorKind
{
    Unknown,
    Extreme,
    Ranked
}

public sealed record MutatorParameter(bool IsInteger, double Default, double Min, double Max)
{
    public double Value => Clamp(Default);

    public double Clamp(double value)
    {
        if (double.IsNaN(value))
        {
            value = Default;
        }

        return Math.Clamp(IsInteger ? Math.Round(value, MidpointRounding.AwayFromZero) : value, Min, Max);
    }

    public static MutatorParameter? Create(bool isInteger, double @default, double min, double max)
    {
        if (isInteger)
        {
            (min, max) = (Math.Ceiling(min), Math.Floor(max));
        }

        return double.IsFinite(@default) && double.IsFinite(min) && double.IsFinite(max) && min <= max
            ? new MutatorParameter(isInteger, @default, min, max)
            : null;
    }
}

public sealed record Mutator(
    string Id,
    string Title,
    string? Description,
    long? RoomId,
    string? RoomName,
    MutatorKind Kind,
    bool Enabled,
    IReadOnlyDictionary<string, MutatorParameter> Parameters)
{
    public TimeSpan? MatchLength =>
        Parameters.TryGetValue("matchSeconds", out var seconds) && seconds.Value is > 0 and <= 24 * 60 * 60
            ? TimeSpan.FromSeconds(seconds.Value)
            : null;
}

public sealed record LiveEvent(string Title, string? Description, DateTimeOffset? EndsAt);

public sealed record Season(string Id, DateTimeOffset? EndsAt);

public sealed record RankedRoom(string ModeTitle, long? RoomId, string? RoomName, TimeSpan? Par);

public sealed record NewsPost(string Title, string? Summary, string? MoreInfoUrl);

public sealed record GameplayConfig
{
    public const int SupportedSchemaVersion = 1;

    public bool DoubleTokens { get; init; }

    public bool ExtremeQuestWeekend { get; init; }

    public string? Spotlight { get; init; }

    public Season? Season { get; init; }

    public NewsPost? Headline { get; init; }

    public IReadOnlyList<LiveEvent> ActiveEvents { get; init; } = Array.Empty<LiveEvent>();

    public IReadOnlyList<Mutator> Mutators { get; init; } = Array.Empty<Mutator>();

    public IReadOnlyList<RankedRoom> RankedRooms { get; init; } = Array.Empty<RankedRoom>();

    public Mutator? FindActiveMutator(CurrentRoom? room) =>
        room is null ? null : Mutators.FirstOrDefault(mutator => mutator.Enabled && room.Is(mutator.RoomId, mutator.RoomName));

    public RankedRoom? FindRankedRoom(CurrentRoom? room) =>
        room is null ? null : RankedRooms.FirstOrDefault(ranked => room.Is(ranked.RoomId, ranked.RoomName));
}

public sealed record CurrentRoom(long? Id, string? Name)
{
    public static CurrentRoom? Create(string? id, string? name)
    {
        var number = long.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : (long?)null;
        var text = GameText.Clean(name, 100)?.TrimStart('^');
        return number is null && string.IsNullOrEmpty(text) ? null : new CurrentRoom(number, text);
    }

    public bool Is(long? id, string? name) => Id is not null && id is not null
        ? Id == id
        : !string.IsNullOrEmpty(Name) && string.Equals(Name, name, StringComparison.OrdinalIgnoreCase);
}
