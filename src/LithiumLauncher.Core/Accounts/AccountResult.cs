namespace LithiumLauncher.Core.Accounts;

public enum AccountOutcome
{
    Created,
    Refused,
    BadUsername,
    BadPassword,
    TooManyTries,
    NotSupported,
    Unreachable,
    Unclear
}

public sealed class AccountResult(AccountOutcome outcome, string message)
{
    public AccountOutcome Outcome { get; } = outcome;

    public string Message { get; } = message;

    public NewAccount? Account { get; init; }

    public TimeSpan? RetryAfter { get; init; }

    public override string ToString() => $"AccountResult({Outcome})";
}
