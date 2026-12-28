using FakeDepotDownloader;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class PreflightTests : IDisposable
{
    private const long Gigabyte = InstallPreflight.Gigabyte;

    private readonly TestWorkspace _workspace = new();
    private readonly StubStorage _storage = new();

    [Theory]
    [InlineData(10.5, true)]
    [InlineData(10.4, false)]
    [InlineData(0, false)]
    public void DownloadNeedsRoomForTheGameAndItsTools(double freeGigabytes, bool enough)
    {
        _storage.FreeBytes = (long)(freeGigabytes * Gigabyte);

        Assert.Equal(enough, Find(downloadsGame: true) is null);
    }

    [Fact]
    public void ShortageSaysHowMuchToFreeAndWhere()
    {
        _storage.FreeBytes = (long)(3.27 * Gigabyte);

        Assert.Equal(
            "There is not enough free space on drive C:. The launcher needs 10.5 GB and 3.2 GB is free. "
            + "Free up 7.3 GB, or choose an install folder on another drive in Settings, then try again.",
            Find(downloadsGame: true));
    }

    [Fact]
    public void AddingFilesToAFinishedGameNeedsLittleRoom()
    {
        _storage.FreeBytes = 2 * Gigabyte;

        Assert.Null(Find(downloadsGame: false));
        Assert.NotNull(Find(downloadsGame: true));
    }

    [Fact]
    public void LauncherDriveIsCheckedSeparately()
    {
        _storage.Other = (_workspace.Paths.Root, new StorageVolume(@"D:\", Gigabyte / 10));

        var problem = Find(downloadsGame: true);

        Assert.Contains("drive D:", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("choose an install folder", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void FilesThatAlreadyArrivedCountTowardsTheTotal()
    {
        Directory.CreateDirectory(_workspace.GameDirectory);
        using (var partial = File.Create(Path.Combine(_workspace.GameDirectory, "level0")))
        {
            partial.SetLength(6 * Gigabyte);
        }

        Assert.Equal(4 * Gigabyte, Preflight().EstimateGameBytes(_workspace.GameDirectory));
    }

    [Fact]
    public void SteamsOwnFileListGivesTheExactSize()
    {
        SyntheticGame.Write(_workspace.GameDirectory);

        Assert.Equal(InstallPreflight.DownloadHeadroomBytes, Preflight().EstimateGameBytes(_workspace.GameDirectory));
    }

    [Fact]
    public void UnknownFreeSpaceDoesNotBlockTheInstall()
    {
        var preflight = new InstallPreflight(ComponentManifest.LoadEmbedded().Game, _workspace.Paths, new BlindStorage());

        Assert.Null(preflight.FindProblem(_workspace.GameDirectory, downloadsGame: true));
    }

    [Theory]
    [InlineData(typeof(UnauthorizedAccessException), "not allowed to save files")]
    [InlineData(typeof(DirectoryNotFoundException), "drive with your install folder")]
    public void FolderThatCannotBeWrittenIsExplained(Type error, string expected)
    {
        _storage.WriteError = (Exception)Activator.CreateInstance(error)!;

        Assert.Contains(expected, Find(downloadsGame: true), StringComparison.Ordinal);
    }

    [Fact]
    public void WriteCheckLeavesNothingBehind()
    {
        Assert.Null(new SystemStorageProbe().TryWrite(_workspace.GameDirectory));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_workspace.GameDirectory));
    }

    [Fact]
    public void WriteCheckReportsAFolderThatIsReallyAFile()
    {
        var file = _workspace.Write("not-a-folder", "x");

        Assert.NotNull(new SystemStorageProbe().TryWrite(file));
    }

    [Fact]
    public void RealFreeSpaceIsReadForFoldersThatDoNotExistYet()
    {
        var volume = new SystemStorageProbe().FindVolume(Path.Combine(_workspace.Root, "not", "there", "yet"));

        Assert.NotNull(volume);
        Assert.True(volume.FreeBytes > 0);
        Assert.NotEqual("", volume.Id);
    }

    public void Dispose() => _workspace.Dispose();

    private InstallPreflight Preflight() => new(ComponentManifest.LoadEmbedded().Game, _workspace.Paths, _storage);

    private string? Find(bool downloadsGame) => Preflight().FindProblem(_workspace.GameDirectory, downloadsGame);

    private sealed class BlindStorage : IStorageProbe
    {
        public StorageVolume? FindVolume(string directory) => null;

        public Exception? TryWrite(string directory) => null;
    }
}
