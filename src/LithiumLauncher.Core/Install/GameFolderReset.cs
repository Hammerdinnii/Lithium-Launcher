using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Game;

namespace LithiumLauncher.Core.Install;

public sealed class GameFolderReset(GameTarget game, AppPaths paths, ILauncherLog log, string? launcherPath = null)
{
    public const string NotOurs =
        "The launcher did not create this folder, so it will not delete it. Use Verify & Repair Files instead, or delete the folder yourself.";

    private const string RemovalMarker = ".removing-";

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

        return IsSame(folder.FullName, paths.DefaultInstallDirectory) || InstallReceipt.Read(folder.FullName)?.Claims(folder.FullName) == true
            ? null
            : NotOurs;
    }

    public string? Delete(string directory)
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

        try
        {
            foreach (var file in new DirectoryInfo(removing).EnumerateFiles("*", OwnFiles).Where(file => file.IsReadOnly))
            {
                file.IsReadOnly = false;
            }

            Directory.Delete(removing, recursive: true);
            log.Info("reset: the game folder was deleted");
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Error("reset: some old files could not be deleted", exception);
            return removing;
        }
    }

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
