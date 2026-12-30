using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Game;

namespace LithiumLauncher.Core.Install;

public sealed class GameFolderReset(GameTarget game, AppPaths paths, ILauncherLog log, string? launcherPath = null)
{
    public const string NotOurs =
        "The launcher did not create this folder, so it will not delete it. Use Verify & Repair Files instead, or delete the folder yourself.";

    public const string UnknownContents =
        "The launcher cannot tell which files in this folder belong to the game. Use Verify & Repair Files first, then try again.";

    private const string RemovalMarker = ".removing-";

    private static readonly string[] AddedEntries =
    [
        DepotMetadata.FolderName,
        InstallReceipt.FileName,
        InstallReceipt.FileName + ".tmp",
        "BepInEx",
        "dotnet",
        "winhttp.dll",
        "doorstop_config.ini",
        ".doorstop_version",
        "changelog.txt",
        "desktop.ini",
        "Thumbs.db"
    ];

    private static readonly EnumerationOptions OwnFiles = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    private readonly InstallDetector _detector = new(game);

    public string? FindRefusal(string directory)
    {
        if (InstallDirectoryPolicy.Validate(directory) is { } problem)
        {
            return problem;
        }

        var folder = new DirectoryInfo(Normalize(directory));
        if (!folder.Exists)
        {
            return "There are no game files to delete yet.";
        }

        if (folder.LinkTarget is not null || folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return "The install folder is a link to another folder, so the launcher will not delete it.";
        }

        if (ProtectedFolders().Any(path => IsSameOrInside(folder.FullName, path)))
        {
            return "The install folder also contains your personal files or the launcher itself, so it will not be deleted.";
        }

        if (IsSame(folder.FullName, paths.DefaultInstallDirectory))
        {
            return null;
        }

        return InstallReceipt.Read(folder.FullName)?.Claims(folder.FullName) == true ? FindForeignContents(folder) : NotOurs;
    }

    public async Task<string?> DeleteAsync(string directory)
    {
        if (FindRefusal(directory) is { } refusal)
        {
            throw new LauncherException(refusal);
        }

        var folder = Normalize(directory);
        GameProcesses.RequireClosed(_detector.Detect(folder));
        var removing = $"{folder}{RemovalMarker}{Guid.NewGuid():N}";
        try
        {
            Directory.Move(folder, removing);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("reset: the game folder is in use", exception);
            throw new LauncherException("Nothing was deleted, because a file in the game folder is open in another program. Close Rec Room and any open game folders, then try again.", exception);
        }

        AllowDeletion(removing);
        if (await FolderCleanup.TryDeleteAsync(removing).ConfigureAwait(false) is { } problem)
        {
            log.Error("reset: some old files could not be deleted", problem);
            return removing;
        }

        log.Info("reset: the game folder was deleted");
        return null;
    }

    private void AllowDeletion(string folder)
    {
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", OwnFiles).Where(file => file.IsReadOnly))
            {
                file.IsReadOnly = false;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("reset: some write-protected files could not be unlocked", exception);
        }
    }

    private string? FindForeignContents(DirectoryInfo folder)
    {
        try
        {
            var known = AddedEntries.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var manifest = DepotMetadata.GetManifestPath(folder.FullName, game.DepotId, game.ManifestNumber);
            var knowsGameFiles = DepotMetadata.HasIntactManifest(manifest);
            if (knowsGameFiles)
            {
                known.UnionWith(DepotMetadata.ReadManifest(manifest).Select(file => file.RelativePath.Split('/')[0]));
            }

            var foreign = folder.EnumerateFileSystemInfos()
                .Where(entry => !known.Contains(entry.Name) && !IsLoaderCrash(entry) && HoldsFiles(entry))
                .Select(entry => entry.Name)
                .Order(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (foreign is null)
            {
                return null;
            }

            return knowsGameFiles
                ? $"The install folder also contains \"{foreign}\", which does not belong to the game. Move it somewhere else first, then try again."
                : UnknownContents;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
        {
            log.Error("reset: the game folder could not be checked", exception);
            return UnknownContents;
        }
    }

    private static bool IsLoaderCrash(FileSystemInfo entry) =>
        entry is FileInfo
        && entry.Name.StartsWith("preloader_", StringComparison.OrdinalIgnoreCase)
        && entry.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase);

    private static bool HoldsFiles(FileSystemInfo entry) =>
        entry is not DirectoryInfo directory || directory.EnumerateFiles("*", SearchOption.AllDirectories).Any();

    private IEnumerable<string> ProtectedFolders()
    {
        var personal = new[]
        {
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.Windows
        }.Select(Environment.GetFolderPath);
        return personal
            .Append(paths.Root)
            .Append(paths.LogsDirectory)
            .Append(launcherPath ?? Environment.ProcessPath)
            .Where(path => !string.IsNullOrEmpty(path))
            .Select(path => Normalize(path!));
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool IsSame(string left, string right) => string.Equals(left, Normalize(right), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string parent, string child) =>
        IsSame(parent, child) || child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
