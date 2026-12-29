using System.Collections.Concurrent;
using LithiumLauncher.Core.Steam;

namespace LithiumLauncher.Tests.Support;

public sealed class StubSteam(string username, string password, params string?[] codes) : ISteamInteraction
{
    private readonly Queue<string?> _codes = new(codes);

    public List<string> CredentialReasons { get; } = [];

    public ConcurrentQueue<SteamGuardChallenge> Challenges { get; } = new();

    public ConcurrentQueue<bool> MobileNotices { get; } = new();

    public Task<SteamCredentials?> RequestCredentialsAsync(string reason, CancellationToken cancellationToken)
    {
        CredentialReasons.Add(reason);
        return Task.FromResult<SteamCredentials?>(new SteamCredentials(username, password));
    }

    public Task<string?> RequestGuardCodeAsync(SteamGuardChallenge challenge, CancellationToken cancellationToken)
    {
        Challenges.Enqueue(challenge);
        return Task.FromResult(_codes.Dequeue());
    }

    public TimeSpan MobileNoticeDelay { get; init; }

    public void NotifyMobileConfirmation(bool isWaiting)
    {
        if (isWaiting)
        {
            Thread.Sleep(MobileNoticeDelay);
        }

        MobileNotices.Enqueue(isWaiting);
    }
}

public sealed class RecordingLog : LithiumLauncher.Core.Diagnostics.ILauncherLog
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public void Info(string message) => Lines.Enqueue(message);

    public void Warn(string message) => Lines.Enqueue(message);

    public void Error(string message, Exception? exception = null) => Lines.Enqueue($"{message} {exception}");
}
