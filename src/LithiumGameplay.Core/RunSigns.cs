namespace LithiumGameplay;

public readonly record struct RunSigns(bool IsPlayerHere, int Players, string LoadStamp);

public sealed record RunProof(DateTimeOffset StartedAt, DateTimeOffset FinishedAt, string Category);
