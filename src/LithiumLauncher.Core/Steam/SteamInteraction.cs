namespace LithiumLauncher.Core.Steam;

public enum SteamGuardMethod
{
    AuthenticatorApp,
    Email
}

public sealed record SteamGuardChallenge(SteamGuardMethod Method, string? EmailHint, bool PreviousCodeRejected);

public sealed record SteamMobileWait(Action UseCode, Action Cancel);

public interface ISteamInteraction
{
    Task<SteamCredentials?> RequestCredentialsAsync(string reason, CancellationToken cancellationToken);

    Task<string?> RequestGuardCodeAsync(SteamGuardChallenge challenge, CancellationToken cancellationToken);

    void NotifyMobileConfirmation(SteamMobileWait? wait);
}
