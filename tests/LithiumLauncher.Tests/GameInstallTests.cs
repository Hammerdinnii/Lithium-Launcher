using FakeDepotDownloader;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class GameInstallTests : IDisposable
{
    private const string SteamKitManifest =
        "0Bf2ccMAAAAKPAoKU2FtcGxlLmV4ZRAJGAAiFMqwSDR2cNTuhFqZtpSH4zqX8o8nKhTWWdltFcehIG9E6zbtcklVYxQIWQo9CgtTYW1wbGVfRGF0YRAAGEAi"
        + "FAKDwVIm4g8dmUUBvEh9PvM4qRejKhQAAAAAAAAAAAAAAAAAAAAAAAAAAApEChJTYW1wbGVfRGF0YVxsZXZlbDAQCxgAIhRynGILdzoZ02dFeH2LxlGPoahU"
        + "WyoUKq5sNclPz7QV2+lfQIuc6R7oRu2+EkgfJAAAAAif5RwQrram2LGy+JdZGICv4qEGIAAoADAAOABAAEjrjoj9Cxe4gRsAAAAAqxXEMg==";

    private readonly TestWorkspace _workspace = new();
    private readonly GameTarget _target = ComponentManifest.LoadEmbedded().Game;

    [Fact]
    public void MissingFolderIsNotInstalled() => Assert.Equal(GameInstallState.NotInstalled, Detect().State);

    [Fact]
    public void FinishedDownloadOfTheRightBuildIsValid()
    {
        SyntheticGame.Write(_workspace.GameDirectory);

        var install = Detect();

        Assert.Equal(GameInstallState.Valid, install.State);
        Assert.Equal(SyntheticGame.ExecutableName, Path.GetFileName(install.ExecutablePath));
    }

    [Fact]
    public void InterruptedDownloadIsIncomplete()
    {
        SyntheticGame.Write(_workspace.GameDirectory, ulong.MaxValue);

        Assert.Equal(GameInstallState.Incomplete, Detect().State);
    }

    [Fact]
    public void AnotherManifestIsADifferentBuild()
    {
        SyntheticGame.Write(_workspace.GameDirectory, 1234567890);

        Assert.Equal(GameInstallState.DifferentBuild, Detect().State);
    }

    [Fact]
    public void GameWithoutSteamMetadataIsUnknown()
    {
        SyntheticGame.Write(_workspace.GameDirectory);
        Directory.Delete(Path.Combine(_workspace.GameDirectory, ".DepotDownloader"), recursive: true);

        Assert.Equal(GameInstallState.UnknownBuild, Detect().State);
    }

    [Fact]
    public void MissingExecutableIsIncomplete()
    {
        SyntheticGame.Write(_workspace.GameDirectory);
        File.Delete(Path.Combine(_workspace.GameDirectory, SyntheticGame.ExecutableName));

        Assert.Equal(GameInstallState.Incomplete, Detect().State);
    }

    [Fact]
    public void CorruptSteamMetadataNeverCountsAsValid()
    {
        SyntheticGame.Write(_workspace.GameDirectory);
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, ".DepotDownloader", "depot.config"), "garbage");

        Assert.Equal(GameInstallState.UnknownBuild, Detect().State);
    }

    [Fact]
    public void ManifestWrittenBySteamKitIsParsed()
    {
        var files = DepotMetadata.ParseManifest(Convert.FromBase64String(SteamKitManifest));

        Assert.Equal(["Sample.exe", "Sample_Data/level0"], files.Select(file => file.RelativePath));
        Assert.Equal([9L, 11L], files.Select(file => file.Size));
        Assert.Equal("2AAE6C35C94FCFB415DBE95F408B9CE91EE846ED", files[1].Sha1);
    }

    [Fact]
    public async Task IntactGameFilesPassOfflineVerification()
    {
        SyntheticGame.Write(_workspace.GameDirectory);

        var report = await new GameFileVerifier(_target).VerifyAsync(_workspace.GameDirectory);

        Assert.True(report!.IsIntact);
        Assert.Equal(SyntheticGame.Files.Count, report.Checked);
    }

    [Fact]
    public async Task DamagedAndMissingGameFilesAreFound()
    {
        SyntheticGame.Write(_workspace.GameDirectory);
        var library = Path.Combine(_workspace.GameDirectory, "GameAssembly.dll");
        await File.WriteAllBytesAsync(library, new byte[new FileInfo(library).Length]);
        File.Delete(Path.Combine(_workspace.GameDirectory, "SyntheticGame_Data", "level0"));

        var report = await new GameFileVerifier(_target).VerifyAsync(_workspace.GameDirectory);

        Assert.Equal(["GameAssembly.dll"], report!.Damaged);
        Assert.Equal(["SyntheticGame_Data/level0"], report.Missing);
    }

    [Fact]
    public async Task AlteredFileListIsNotTrusted()
    {
        SyntheticGame.Write(_workspace.GameDirectory);
        var manifest = DepotMetadata.GetManifestPath(_workspace.GameDirectory, _target.DepotId, _target.ManifestNumber);
        await File.AppendAllTextAsync(manifest, "x");

        Assert.Null(await new GameFileVerifier(_target).VerifyAsync(_workspace.GameDirectory));
    }

    [Fact]
    public void UnityVersionIsReadFromTheGame()
    {
        SyntheticGame.Write(_workspace.GameDirectory);

        Assert.Equal(SyntheticGame.UnityVersion, UnityVersionReader.Read(Path.Combine(_workspace.GameDirectory, SyntheticGame.ExecutableName)));
    }

    public void Dispose() => _workspace.Dispose();

    private GameInstall Detect() => new InstallDetector(_target).Detect(_workspace.GameDirectory);
}
