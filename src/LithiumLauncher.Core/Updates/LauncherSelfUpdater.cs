using System.ComponentModel;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Core.Updates;

public enum UpdateStage
{
    Checking,
    Downloading,
    Verifying,
    Restarting
}

public readonly record struct UpdateProgress(UpdateStage Stage, DownloadProgress Download = default);

public sealed record SelfUpdateOptions
{
    public string? LauncherPath { get; init; } = Environment.ProcessPath;

    public int ProcessId { get; init; } = Environment.ProcessId;

    public string CurrentVersion { get; init; } = BuildInfo.Version;

    public Func<bool> IsGameRunning { get; init; } = GameProcesses.IsGameRunning;

    public IStorageProbe Storage { get; init; } = new SystemStorageProbe();

    public IUpdateProcesses Processes { get; init; } = new SystemUpdateProcesses();

    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan HandoffTimeout { get; init; } = TimeSpan.FromSeconds(60);
}

public sealed class LauncherSelfUpdater(HttpClient httpClient, AppPaths paths, ILauncherLog log, SelfUpdateOptions options)
{
    public const string GameRunning = "Rec Room is running. Close it first, then update the launcher.";

    public const string ReadOnlyFolder =
        "Windows does not let the launcher change files in its own folder. Download the new version yourself, or move the launcher to a folder such as your desktop.";

    public const string WrongChecksum =
        "The downloaded file does not match the SHA-256 checksum of the release, so it was deleted and not used. Try again, or use the release page.";

    public const string NotAProgram = "The downloaded file is not a Windows program, so it was deleted and not used. Try again later.";

    public const long MaxBytes = 500L * 1024 * 1024;

    private static readonly TimeSpan SignalPause = TimeSpan.FromMilliseconds(100);

    private readonly ReleaseFinder _finder = new(httpClient);

    public async Task UpdateAsync(UpdateRequest request, IProgress<UpdateProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        RequireNewer(request.Version);
        var target = RequireReplaceable();
        RequireGameClosed();

        progress?.Report(new UpdateProgress(UpdateStage.Checking));
        var release = await _finder.FindAsync(request, cancellationToken).ConfigureAwait(false);
        RequireSpace(target, release.SizeBytes);
        log.Info($"launcher update: downloading version {release.Version} from {release.Address.Host}");

        var staged = await DownloadAsync(release, request.Server, progress, cancellationToken).ConfigureAwait(false);
        var handedOver = false;
        try
        {
            RequireGameClosed();
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new UpdateProgress(UpdateStage.Restarting));
            await HandOverAsync(staged, release.Sha256, target).ConfigureAwait(false);
            handedOver = true;
            log.Info($"launcher update: version {release.Version} was verified and takes over now");
        }
        finally
        {
            if (!handedOver)
            {
                UpdateFiles.TryDelete(staged);
            }
        }
    }

    public async Task<string> DownloadAsync(
        LauncherRelease release,
        Uri? server,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var staged = UpdateFiles.GetStagedPath(paths, release.Version);
        var partial = staged + UpdateFiles.PartialSuffix;
        try
        {
            Directory.CreateDirectory(paths.Updates);
            File.Delete(staged);
            await StreamToFileAsync(release, server, partial, progress, cancellationToken).ConfigureAwait(false);

            progress?.Report(new UpdateProgress(UpdateStage.Verifying));
            if (!UpdateFiles.IsWindowsProgram(partial))
            {
                throw new LauncherException(NotAProgram);
            }

            await (await UpdateFiles.OpenVerifiedAsync(partial, release.Sha256, cancellationToken).ConfigureAwait(false)).DisposeAsync().ConfigureAwait(false);
            File.Move(partial, staged, overwrite: true);
            return staged;
        }
        catch (ComponentIntegrityException exception)
        {
            throw new LauncherException(WrongChecksum, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new LauncherException("The update could not be downloaded. Check your connection and try again.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LauncherException(DescribeFileError(exception), exception);
        }
        finally
        {
            UpdateFiles.TryDelete(partial);
        }
    }

    private static string DescribeFileError(Exception exception) =>
        FileProblem.IsDiskFull(exception) ? "Your disk is full. Free up some space, then try again."
        : exception is FileNotFoundException || FileProblem.IsAntivirusBlock(exception) ? FileProblem.Antivirus
        : "The update could not be saved on your PC. Check that your antivirus is not blocking the launcher, then try again.";

    private static async Task<int> ReadFromNetworkAsync(Stream source, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new HttpRequestException("The connection was interrupted.", exception);
        }
    }

    private async Task StreamToFileAsync(
        LauncherRelease release,
        Uri? server,
        string partial,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(options.StallTimeout);
        try
        {
            using var response = await ReleaseFinder.OpenAsync(httpClient, release.Address, server, stall.Token).ConfigureAwait(false);
            var limit = release.SizeBytes ?? MaxBytes;
            var total = release.SizeBytes ?? response.Content.Headers.ContentLength ?? 0;
            await using var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            long received = 0;
            int read;
            progress?.Report(new UpdateProgress(UpdateStage.Downloading, new DownloadProgress(0, total)));
            while ((read = await ReadFromNetworkAsync(source, buffer, stall.Token).ConfigureAwait(false)) > 0)
            {
                received += read;
                if (received > limit || received > MaxBytes)
                {
                    throw new LauncherException("The download is larger than the release says, so it was deleted and not used. Try again later.");
                }

                await target.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                progress?.Report(new UpdateProgress(UpdateStage.Downloading, new DownloadProgress(received, total)));
                stall.CancelAfter(options.StallTimeout);
            }

            if (received == 0)
            {
                throw new LauncherException(NotAProgram);
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LauncherException("The download of the update stalled. Check your connection and try again.", exception);
        }
    }

    private async Task HandOverAsync(string staged, string sha256, string target)
    {
        try
        {
            await using var locked = await UpdateFiles.OpenVerifiedAsync(staged, sha256).ConfigureAwait(false);
            using var process = options.Processes.Start(staged, UpdateArguments.ForSwap(options.ProcessId, target));
            var deadline = DateTime.UtcNow + options.HandoffTimeout;
            while (!UpdateSignal.IsRaised(options.ProcessId))
            {
                if (process.ExitCode is not null || DateTime.UtcNow > deadline)
                {
                    process.Kill();
                    throw new LauncherException($"The new version did not start, so nothing was changed. {FileProblem.Blocked}");
                }

                await Task.Delay(SignalPause).ConfigureAwait(false);
            }
        }
        catch (ComponentIntegrityException exception)
        {
            throw new LauncherException(WrongChecksum, exception);
        }
        catch (Win32Exception exception)
        {
            throw new LauncherException(FileProblem.Blocked, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LauncherException(DescribeFileError(exception), exception);
        }
    }

    private void RequireNewer(string version)
    {
        if (LauncherVersion.TryParse(version) is not { } wanted
            || LauncherVersion.TryParse(options.CurrentVersion) is not { } current
            || wanted.CompareTo(current) <= 0
            || wanted.ToString() != version)
        {
            throw new LauncherException("You already have the newest version of the launcher.");
        }
    }

    private string RequireReplaceable()
    {
        string? target;
        try
        {
            target = UpdateFiles.ResolveTarget(paths, options.LauncherPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LauncherException(ReadOnlyFolder, exception);
        }

        if (target is null)
        {
            throw new LauncherException("This copy of the launcher cannot replace itself. Download the new version from the release page.");
        }

        return options.Storage.TryWrite(Path.GetDirectoryName(target)!) is { } problem
            ? throw new LauncherException(ReadOnlyFolder, problem)
            : target;
    }

    private void RequireGameClosed()
    {
        if (options.IsGameRunning())
        {
            throw new LauncherException(GameRunning);
        }
    }

    private void RequireSpace(string target, long? size)
    {
        if (size is not { } needed)
        {
            return;
        }

        var staging = options.Storage.FindVolume(paths.Updates);
        var destination = options.Storage.FindVolume(Path.GetDirectoryName(target)!);
        var isShared = staging is not null && staging.Id == destination?.Id;
        if (staging?.FreeBytes < (isShared ? 2 * needed : needed) || destination?.FreeBytes < needed)
        {
            var megabytes = (isShared ? 2 * needed : needed) / (1024 * 1024) + 1;
            throw new LauncherException($"There is not enough free disk space for the update. Free up {megabytes} MB, then try again.");
        }
    }
}
