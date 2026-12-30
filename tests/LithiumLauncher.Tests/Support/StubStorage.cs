using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Tests.Support;

public sealed class StubStorage : IStorageProbe
{
    private readonly SystemStorageProbe _system = new();

    public long FreeBytes { get; set; } = 500 * InstallPreflight.Gigabyte;

    public string Volume { get; set; } = @"C:\";

    public (string Folder, StorageVolume Volume)? Other { get; set; }

    public Exception? WriteError { get; set; }

    public StorageVolume? FindVolume(string directory) =>
        Other is { } other && directory.StartsWith(other.Folder, StringComparison.Ordinal) ? other.Volume : new StorageVolume(Volume, FreeBytes);

    public Exception? TryWrite(string directory) => WriteError ?? _system.TryWrite(directory);
}
