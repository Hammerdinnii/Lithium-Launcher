using System.Diagnostics;

namespace LithiumLauncher.Core.Launch;

public interface IGameProcess : IDisposable
{
    Task<int> WaitForExitAsync(CancellationToken cancellationToken);
}

public interface IGameStarter
{
    IGameProcess Start(ProcessStartInfo start);
}

public sealed class SystemGameStarter : IGameStarter
{
    public IGameProcess Start(ProcessStartInfo start) =>
        new RunningGame(Process.Start(start) ?? throw new LauncherException("The game could not be started."));

    private sealed class RunningGame(Process process) : IGameProcess
    {
        public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode;
        }

        public void Dispose() => process.Dispose();
    }
}

public sealed record GameSession(
    IGameProcess Process,
    string InstallDirectory,
    Configuration.LaunchMode Mode,
    GameLogs Logs,
    bool IsFirstLaunch = false) : IDisposable
{
    public IReadOnlyList<string> SkippedPlugins { get; init; } = [];

    public void Dispose() => Process.Dispose();
}
