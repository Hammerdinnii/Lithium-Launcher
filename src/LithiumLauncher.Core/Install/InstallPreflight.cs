using System.Globalization;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Game;

namespace LithiumLauncher.Core.Install;

public sealed class InstallPreflight(GameTarget target, AppPaths paths, IStorageProbe probe)
{
    public const long Gigabyte = 1L << 30;
    public const long AddedFilesBytes = Gigabyte;
    public const long ToolBytes = Gigabyte / 2;
    public const long DownloadHeadroomBytes = 2 * Gigabyte;

    private static readonly EnumerationOptions EveryFile = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public string? FindProblem(string installDirectory, bool downloadsGame)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(installDirectory));
        if (!string.IsNullOrEmpty(root) && !Directory.Exists(root))
        {
            return $"Drive {DescribeVolume(root)} is not connected. Connect it, or choose another install folder in Settings.";
        }

        return FindSpaceProblem(installDirectory, downloadsGame) ?? FindWriteProblem(installDirectory);
    }

    public bool IsDiskFull(string installDirectory) => probe.FindVolume(installDirectory) is { FreeBytes: < Gigabyte / 4 };

    internal long EstimateGameBytes(string installDirectory)
    {
        var total = ReadExactGameBytes(installDirectory) is { } exact
            ? exact + DownloadHeadroomBytes
            : target.RequiredFreeGigabytes * Gigabyte;
        return Math.Max(DownloadHeadroomBytes, total - CountExistingBytes(installDirectory));
    }

    private string? FindSpaceProblem(string installDirectory, bool downloadsGame)
    {
        var needed = downloadsGame ? EstimateGameBytes(installDirectory) : AddedFilesBytes;
        if (probe.FindVolume(installDirectory) is not { } game)
        {
            return null;
        }

        var tools = probe.FindVolume(paths.Root);
        if (tools is not null && string.Equals(tools.Id, game.Id, StringComparison.OrdinalIgnoreCase))
        {
            return DescribeShortage(game, needed + ToolBytes, "or choose an install folder on another drive in Settings, ");
        }

        return DescribeShortage(game, needed, "or choose an install folder on another drive in Settings, ")
            ?? (tools is null ? null : DescribeShortage(tools, ToolBytes, ""));
    }

    private string? FindWriteProblem(string installDirectory) => probe.TryWrite(installDirectory) switch
    {
        null => null,
        UnauthorizedAccessException =>
            "The launcher is not allowed to save files in the install folder. Choose another folder in Settings. "
            + "If this one worked before, your antivirus or Windows ransomware protection may be guarding it.",
        var exception => FileProblem.Describe(exception)
    };

    private static string? DescribeShortage(StorageVolume volume, long needed, string alternative)
    {
        if (volume.FreeBytes >= needed)
        {
            return null;
        }

        return $"There is not enough free space on drive {DescribeVolume(volume.Id)}. "
            + $"The launcher needs {DescribeSize(needed)} and {DescribeSize(volume.FreeBytes, roundUp: false)} is free. "
            + $"Free up {DescribeSize(needed - volume.FreeBytes)}, {alternative}then try again.";
    }

    private static string DescribeVolume(string id) => id.Length is 2 or 3 && id[1] == ':' ? id[..2] : id;

    private static string DescribeSize(long bytes, bool roundUp = true)
    {
        var tenths = (double)bytes / Gigabyte * 10;
        var rounded = (roundUp ? Math.Ceiling(tenths) : Math.Floor(tenths)) / 10;
        return rounded.ToString("0.#", CultureInfo.InvariantCulture) + " GB";
    }

    private long? ReadExactGameBytes(string installDirectory)
    {
        try
        {
            var manifest = DepotMetadata.GetManifestPath(installDirectory, target.DepotId, target.ManifestNumber);
            return DepotMetadata.HasIntactManifest(manifest) ? DepotMetadata.ReadManifest(manifest).Sum(file => file.Size) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
        {
            return null;
        }
    }

    private static long CountExistingBytes(string installDirectory)
    {
        if (!Directory.Exists(installDirectory))
        {
            return 0;
        }

        try
        {
            return new DirectoryInfo(installDirectory).EnumerateFiles("*", EveryFile).Sum(file => file.Length);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
