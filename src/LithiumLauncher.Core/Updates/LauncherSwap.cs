using System.ComponentModel;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Diagnostics;

namespace LithiumLauncher.Core.Updates;

public enum SwapResult
{
    Updated,
    Refused,
    AlreadyOpen,
    StillRunning,
    NotReplaced,
    DidNotStart
}

public interface ISwapFiles
{
    void Copy(string source, string destination);

    void Move(string source, string destination);
}

public sealed class SystemSwapFiles : ISwapFiles
{
    public void Copy(string source, string destination) => File.Copy(source, destination, overwrite: true);

    public void Move(string source, string destination) => File.Move(source, destination, overwrite: true);
}

public sealed record SwapOptions
{
    public TimeSpan ExitTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan Pause { get; init; } = TimeSpan.FromMilliseconds(250);

    public int Attempts { get; init; } = 20;
}

public sealed class LauncherSwap(
    AppPaths paths,
    ILauncherLog log,
    IUpdateProcesses processes,
    Func<IDisposable?> claimInstance,
    ISwapFiles? files = null,
    SwapOptions? options = null)
{
    private readonly ISwapFiles _files = files ?? new SystemSwapFiles();
    private readonly SwapOptions _options = options ?? new SwapOptions();

    public async Task<SwapResult> RunAsync(string? stagedPath, UpdateArguments arguments)
    {
        string? staged, target;
        try
        {
            staged = UpdateFiles.ResolveStaged(paths, stagedPath);
            target = UpdateFiles.ResolveTarget(paths, arguments.Target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("launcher update: the files could not be read, so nothing was changed", exception);
            return SwapResult.Refused;
        }

        if (staged is null || target is null || arguments.ProcessId is not { } launcher || launcher == Environment.ProcessId)
        {
            log.Error("launcher update: refused, because it was not started by the launcher in the right way");
            return SwapResult.Refused;
        }

        using var signal = UpdateSignal.Raise(launcher);
        if (!await processes.WaitForExitAsync(launcher, _options.ExitTimeout).ConfigureAwait(false))
        {
            log.Error("launcher update: the old launcher did not close in time, so nothing was changed");
            StartOriginal(target, UpdateFailure.StillRunning, staged);
            return SwapResult.StillRunning;
        }

        using (var instance = await ClaimInstanceAsync().ConfigureAwait(false))
        {
            if (instance is null)
            {
                log.Warn("launcher update: another launcher window is open, so nothing was changed");
                return SwapResult.AlreadyOpen;
            }

            if (!await ReplaceAsync(staged, target).ConfigureAwait(false))
            {
                instance.Dispose();
                StartOriginal(target, UpdateFailure.NotReplaced, staged);
                return SwapResult.NotReplaced;
            }
        }

        if (await StartUpdatedAsync(target, staged).ConfigureAwait(false))
        {
            return SwapResult.Updated;
        }

        using (await ClaimInstanceAsync().ConfigureAwait(false))
        {
            await RestoreAsync(target).ConfigureAwait(false);
        }

        StartOriginal(target, UpdateFailure.DidNotStart, staged);
        return SwapResult.DidNotStart;
    }

    private static async Task<(long Size, string Sha256)> MeasureAsync(string path) =>
        (new FileInfo(path).Length, await Sha256Hash.ComputeFileAsync(path).ConfigureAwait(false));

    private async Task<bool> ReplaceAsync(string staged, string target)
    {
        var incoming = target + UpdateFiles.IncomingSuffix;
        var movedAway = false;
        try
        {
            var expected = await MeasureAsync(staged).ConfigureAwait(false);
            await RetryAsync(() => _files.Copy(staged, incoming)).ConfigureAwait(false);
            await RequireAsync(incoming, expected).ConfigureAwait(false);
            await RetryAsync(() => _files.Move(target, target + UpdateFiles.BackupSuffix)).ConfigureAwait(false);
            movedAway = true;
            await RetryAsync(() => _files.Move(incoming, target)).ConfigureAwait(false);
            await RequireAsync(target, expected).ConfigureAwait(false);
            log.Info("launcher update: the new version is in place and verified");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("launcher update: the launcher file could not be replaced", exception);
            if (movedAway)
            {
                await RestoreAsync(target).ConfigureAwait(false);
            }

            UpdateFiles.TryDelete(incoming);
            return false;
        }
    }

    private static async Task RequireAsync(string path, (long Size, string Sha256) expected)
    {
        if (await MeasureAsync(path).ConfigureAwait(false) != expected)
        {
            throw new IOException("The copied file is not the same as the verified update.");
        }
    }

    private async Task RestoreAsync(string target)
    {
        try
        {
            await RetryAsync(() => _files.Move(target + UpdateFiles.BackupSuffix, target)).ConfigureAwait(false);
            log.Info("launcher update: the previous version was put back");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("launcher update: the previous version could not be put back", exception);
        }
    }

    private async Task<bool> StartUpdatedAsync(string target, string staged)
    {
        try
        {
            using var process = processes.Start(target, UpdateArguments.ForCleanup(staged));
            var deadline = DateTime.UtcNow + _options.StartTimeout;
            while (File.Exists(target + UpdateFiles.BackupSuffix) && DateTime.UtcNow < deadline)
            {
                if (process.ExitCode is { } code)
                {
                    log.Warn($"launcher update: the new version closed with code {code} while it started");
                    return code == 0;
                }

                await Task.Delay(_options.Pause).ConfigureAwait(false);
            }

            return true;
        }
        catch (Win32Exception exception)
        {
            log.Error("launcher update: the new version could not be started", exception);
            return false;
        }
    }

    private void StartOriginal(string target, UpdateFailure failure, string staged)
    {
        try
        {
            var original = File.Exists(target) ? target : target + UpdateFiles.BackupSuffix;
            processes.Start(original, UpdateArguments.ForFailure(failure, staged)).Dispose();
        }
        catch (Win32Exception exception)
        {
            log.Error("launcher update: the previous version could not be started again", exception);
        }
    }

    private async Task<IDisposable?> ClaimInstanceAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            if (claimInstance() is { } instance)
            {
                return instance;
            }

            if (attempt >= _options.Attempts)
            {
                return null;
            }

            await Task.Delay(_options.Pause).ConfigureAwait(false);
        }
    }

    private async Task RetryAsync(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception exception) when (attempt < _options.Attempts && exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(_options.Pause).ConfigureAwait(false);
            }
        }
    }
}
