using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Core.Configuration;

public static class InstallDirectoryPolicy
{
    public static string? Validate(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return "Choose an install folder first.";
        }

        if (!Path.IsPathFullyQualified(directory))
        {
            return "The install folder must be a full path.";
        }

        if (directory.StartsWith(@"\\?\", StringComparison.Ordinal) || directory.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return "That folder path is not valid.";
        }

        string full;
        try
        {
            full = Trim(Path.GetFullPath(directory));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "That folder path is not valid.";
        }

        if (Path.GetPathRoot(full) is { } root && Same(Trim(root), full))
        {
            return "Choose a folder, not a whole drive.";
        }

        foreach (var folder in ExactlyForbidden())
        {
            if (Same(folder, full))
            {
                return "That folder holds your personal or system files. Choose a new folder inside it instead.";
            }
        }

        foreach (var folder in SystemFolders())
        {
            if (Same(folder, full) || IsInside(folder, full))
            {
                return "The game cannot be installed inside a Windows system folder.";
            }
        }

        var segments = full.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (segments.Contains("steamapps", StringComparer.OrdinalIgnoreCase))
        {
            return "Steam manages that folder and may change or remove the files. Choose a folder outside your Steam library.";
        }

        return null;
    }

    public static bool IsSafeToPopulate(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return true;
        }

        return !Directory.EnumerateFileSystemEntries(directory).Any()
            || Directory.Exists(Path.Combine(directory, ".DepotDownloader"))
            || File.Exists(InstallReceipt.GetPath(directory))
            || File.Exists(Path.Combine(directory, "GameAssembly.dll"));
    }

    private static IEnumerable<string> ExactlyForbidden() => Resolve(
        Environment.SpecialFolder.UserProfile,
        Environment.SpecialFolder.Desktop,
        Environment.SpecialFolder.MyDocuments,
        Environment.SpecialFolder.LocalApplicationData,
        Environment.SpecialFolder.ApplicationData,
        Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.ProgramFilesX86);

    private static IEnumerable<string> SystemFolders() => Resolve(
        Environment.SpecialFolder.Windows,
        Environment.SpecialFolder.System);

    private static IEnumerable<string> Resolve(params Environment.SpecialFolder[] folders) => folders
        .Select(Environment.GetFolderPath)
        .Where(path => !string.IsNullOrEmpty(path))
        .Select(Trim)
        .Distinct(StringComparer.OrdinalIgnoreCase);

    private static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string parent, string child) =>
        child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
