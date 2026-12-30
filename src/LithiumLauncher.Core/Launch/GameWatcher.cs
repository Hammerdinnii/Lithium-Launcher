using System.Diagnostics;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Trust;

namespace LithiumLauncher.Core.Launch;

public sealed record GameWatchOptions
{
    public TimeSpan EarlyExit { get; init; } = TimeSpan.FromSeconds(20);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan ServerRecheck { get; init; } = TimeSpan.FromSeconds(30);
}

public sealed record GameChecks
{
    public Func<CancellationToken, Task<QuarantineReport?>> FindMissingFiles { get; init; } = _ => Task.FromResult<QuarantineReport?>(null);

    public Func<CancellationToken, Task<bool?>> IsServerReachable { get; init; } = _ => Task.FromResult<bool?>(null);

    public Func<bool?> IsSteamVrInstalled { get; init; } = () => null;
}

public sealed record GameSessionSummary(int ExitCode, int Seconds, LaunchMode Mode, GameProblem? Problem);

public sealed class GameWatcher(ILauncherLog log, GameWatchOptions? options = null)
{
    private readonly GameWatchOptions _options = options ?? new GameWatchOptions();

    public Task<GameSessionSummary> WatchAsync(
        GameSession session,
        GameChecks checks,
        IProgress<GameProblem>? problems = null,
        IProgress<TimeSpan>? firstLaunchPrepared = null,
        CancellationToken cancellationToken = default) =>
        new Watch(session, checks, problems, firstLaunchPrepared, log, _options, cancellationToken).RunAsync();

    private sealed class Watch(
        GameSession session,
        GameChecks checks,
        IProgress<GameProblem>? problems,
        IProgress<TimeSpan>? firstLaunchPrepared,
        ILauncherLog log,
        GameWatchOptions options,
        CancellationToken cancellationToken)
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly GameLogScanner _scanner = new();
        private GameProblem? _problem;
        private TimeSpan _nextServerCheck;
        private int _knownConnectionErrors;
        private bool _isPreparing = session.IsFirstLaunch;

        private bool HasFatalLog => _scanner.Finding is not null || session.Logs.HasNewLoaderCrash();

        public async Task<GameSessionSummary> RunAsync()
        {
            var exit = session.Process.WaitForExitAsync(cancellationToken);
            while (await Task.WhenAny(exit, Task.Delay(options.PollInterval, cancellationToken)).ConfigureAwait(false) != exit)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Scan(gameHasClosed: false);
                CheckFirstLaunch();
                if (_problem is null && await FindProblemWhileRunningAsync().ConfigureAwait(false) is { } found)
                {
                    Report(found);
                }
            }

            var code = await exit.ConfigureAwait(false);
            _clock.Stop();
            Scan(gameHasClosed: true);
            var seconds = (int)_clock.Elapsed.TotalSeconds;
            log.Info($"launch: game closed with code {code} after {seconds} s");
            var closedEarly = code != 0 && _clock.Elapsed <= options.EarlyExit;
            if (closedEarly || (_problem is null && HasFatalLog))
            {
                Report(await ExplainAsync(code, closedEarly).ConfigureAwait(false));
            }

            return new GameSessionSummary(code, seconds, session.Mode, _problem);
        }

        private void Scan(bool gameHasClosed)
        {
            _scanner.Read(session.Logs.ReadNewLines(gameHasClosed));
            _scanner.ReadUnity(session.Logs.ReadNewUnityLines(gameHasClosed));
        }

        private void CheckFirstLaunch()
        {
            if (!_isPreparing || FirstLaunch.IsPending(session.InstallDirectory))
            {
                return;
            }

            _isPreparing = false;
            log.Info($"launch: the first start finished its setup after {(int)_clock.Elapsed.TotalSeconds} s");
            firstLaunchPrepared?.Report(_clock.Elapsed);
        }

        private async Task<GameProblem?> FindProblemWhileRunningAsync()
        {
            if (HasFatalLog || (_scanner.MentionsVrTrouble && session.Mode == LaunchMode.VR))
            {
                return await ExplainAsync(null, closedEarly: false).ConfigureAwait(false);
            }

            if (_scanner.ConnectionErrors == _knownConnectionErrors || _clock.Elapsed < _nextServerCheck)
            {
                return null;
            }

            _knownConnectionErrors = _scanner.ConnectionErrors;
            _nextServerCheck = _clock.Elapsed + options.ServerRecheck;
            return await checks.IsServerReachable(cancellationToken).ConfigureAwait(false) == false
                ? GameProblem.Explain(new GameEvidence { ServerReachable = false, Mode = session.Mode })
                : null;
        }

        private async Task<GameProblem> ExplainAsync(int? exitCode, bool closedEarly) => GameProblem.Explain(new GameEvidence
        {
            ExitCode = exitCode,
            ClosedEarly = closedEarly,
            Uptime = _clock.Elapsed,
            Mode = session.Mode,
            Missing = await FindMissingFilesAsync().ConfigureAwait(false),
            LogFinding = _scanner.Finding ?? (session.Logs.HasNewLoaderCrash() ? GameProblemKind.LoaderFailed : null),
            LogMentionsVrTrouble = _scanner.MentionsVrTrouble,
            SteamVrFound = session.Mode == LaunchMode.VR ? checks.IsSteamVrInstalled() : null,
            ServerReachable = closedEarly ? await checks.IsServerReachable(cancellationToken).ConfigureAwait(false) : null
        });

        private async Task<QuarantineReport?> FindMissingFilesAsync()
        {
            try
            {
                return await checks.FindMissingFiles(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                log.Error("launch: files could not be checked", exception);
                return null;
            }
        }

        private void Report(GameProblem found)
        {
            _problem = found;
            log.Warn($"launch: {found.Kind}. {found.Message}");
            problems?.Report(found);
        }
    }
}
