using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace LithiumLauncher.Core.Install;

public sealed record StorageVolume(string Id, long FreeBytes);

public interface IStorageProbe
{
    StorageVolume? FindVolume(string directory);

    Exception? TryWrite(string directory);
}

public sealed class SystemStorageProbe : IStorageProbe
{
    public StorageVolume? FindVolume(string directory)
    {
        try
        {
            return FindExistingFolder(directory) is { } existing
                ? OperatingSystem.IsWindows() ? ReadWindowsVolume(existing) : ReadVolume(existing)
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public Exception? TryWrite(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $".lithium-write-test-{Guid.NewGuid():N}");
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write("lithium"u8);
            }

            File.Delete(probe);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception;
        }
    }

    private static string? FindExistingFolder(string directory)
    {
        var current = Path.GetFullPath(directory);
        while (!Directory.Exists(current))
        {
            if (Path.GetDirectoryName(current) is not { Length: > 0 } parent)
            {
                return null;
            }

            current = parent;
        }

        return current;
    }

    private static StorageVolume? ReadVolume(string existing)
    {
        var mount = DriveInfo.GetDrives()
            .Select(drive => drive.Name)
            .Where(name => existing.StartsWith(name, StringComparison.Ordinal))
            .MaxBy(name => name.Length);
        return mount is null ? null : new StorageVolume(mount, new DriveInfo(existing).AvailableFreeSpace);
    }

    [SupportedOSPlatform("windows")]
    private static StorageVolume? ReadWindowsVolume(string existing)
    {
        var volume = new char[Math.Max(260, existing.Length + 2)];
        if (!GetVolumePathNameW(existing, volume, volume.Length)
            || !GetDiskFreeSpaceExW(Path.TrimEndingDirectorySeparator(existing) + Path.DirectorySeparatorChar, out var available, out _, out _))
        {
            return null;
        }

        var name = new string(volume, 0, Math.Max(0, Array.IndexOf(volume, '\0')));
        return new StorageVolume(name, (long)Math.Min(available, long.MaxValue));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathNameW(string fileName, [Out] char[] volumePathName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string directoryName, out ulong available, out ulong total, out ulong free);
}
