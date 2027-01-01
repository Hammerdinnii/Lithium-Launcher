using LithiumLauncher.Core.Diagnostics;

namespace LithiumLauncher.Core.Updates;

public sealed class UpdateCleanup(AppPaths paths, ILauncherLog log, int attempts = 40, TimeSpan? pause = null)
{
    private readonly TimeSpan _pause = pause ?? TimeSpan.FromMilliseconds(250);

    public async Task RunAsync(string? launcherPath, string? stagedPath)
    {
        try
        {
            if (UpdateFiles.ResolveTarget(paths, launcherPath) is { } launcher)
            {
                await DeleteAsync(launcher + UpdateFiles.BackupSuffix).ConfigureAwait(false);
                await DeleteAsync(launcher + UpdateFiles.IncomingSuffix).ConfigureAwait(false);
            }

            if (UpdateFiles.ResolveStaged(paths, stagedPath) is { } staged)
            {
                await DeleteAsync(staged).ConfigureAwait(false);
                log.Info("launcher update: finished and cleaned up");
            }
            else if (stagedPath is not null)
            {
                log.Warn("launcher update: a file outside the update folder was not deleted");
            }

            DeleteLeftovers();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("launcher update: old files could not be removed", exception);
        }
    }

    private async Task DeleteAsync(string path)
    {
        for (var attempt = 1; File.Exists(path) && !UpdateFiles.TryDelete(path) && attempt < attempts; attempt++)
        {
            await Task.Delay(_pause).ConfigureAwait(false);
        }
    }

    private void DeleteLeftovers()
    {
        if (!Directory.Exists(paths.Updates))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(paths.Updates))
        {
            var name = file.EndsWith(UpdateFiles.PartialSuffix, StringComparison.OrdinalIgnoreCase) ? file[..^UpdateFiles.PartialSuffix.Length] : file;
            if (UpdateFiles.ResolveStaged(paths, name) is not null)
            {
                UpdateFiles.TryDelete(file);
            }
        }
    }
}
