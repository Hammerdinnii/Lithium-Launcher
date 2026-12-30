namespace LithiumLauncher.Core.Status;

public enum ServerState
{
    NotConfigured,
    Offline,
    Maintenance,
    Degraded,
    Online
}

public sealed record WeeklyChallenge(string Title, string? Description, string? Reward, DateTimeOffset? EndsAt);

public sealed record ServerStatus
{
    public required ServerState State { get; init; }

    public string? Message { get; init; }

    public int? PlayersOnline { get; init; }

    public int? PlayersMax { get; init; }

    public WeeklyChallenge? WeeklyChallenge { get; init; }

    public DateTimeOffset CheckedAt { get; init; } = DateTimeOffset.UtcNow;

    public static ServerStatus NotConfigured(string? message = null) => new()
    {
        State = ServerState.NotConfigured,
        Message = message ?? "No server address is set yet."
    };

    public static ServerStatus Offline(string message) => new() { State = ServerState.Offline, Message = message };
}
