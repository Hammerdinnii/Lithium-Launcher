using FakeDepotDownloader;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Redirector;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Core.Trust;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("Steam")]
public sealed class InstallPipelineTests : IDisposable
{
    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly StubSteam _steam = new("player_one", "correct-horse-battery");
    private readonly List<InstallProgress> _progress = [];
    private readonly StubHttpHandler _http;
    private ComponentManifest _manifest;

    public InstallPipelineTests() => (_manifest, _http) = TestComponents.CreateCatalog();

    private LauncherConfig Config => TestComponents.Config(_workspace.GameDirectory);

    [Fact]
    public async Task CleanInstallCompletesAllFiveSteps()
    {
        var result = await RunAsync(Config);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(
            [SetupStep.GameFiles, SetupStep.BepInEx, SetupStep.Redirector, SetupStep.Configuration, SetupStep.Ready],
            _progress.Where(update => update.State == SetupState.Completed).Select(update => update.Step));
        Assert.Single(_steam.CredentialReasons);
        Assert.True((await Inspector().InspectAsync(Config)).IsReady);
        Assert.False(Directory.Exists(_workspace.Paths.ToolSessions));
    }

    [Fact]
    public async Task ExistingInstallNeedsNoSteamSignIn()
    {
        SyntheticGame.Write(_workspace.GameDirectory);

        var result = await RunAsync(Config);

        Assert.True(result.Succeeded, result.Message);
        Assert.Empty(_steam.CredentialReasons);
        Assert.DoesNotContain("https://downloads.test/depotdownloader", _http.Requests);
    }

    [Fact]
    public async Task RepairRestoresTamperedPlumbingWithoutSteam()
    {
        await RunAsync(Config);
        _steam.CredentialReasons.Clear();
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, "BepInEx", "plugins", "RecNetPlugin.dll"), "malware");
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, "dotnet", "coreclr.dll"), "malware");
        Assert.False((await Inspector().InspectAsync(Config)).IsReady);

        var result = await RunAsync(Config, verifyEverything: true);

        Assert.True(result.Succeeded, result.Message);
        Assert.Empty(_steam.CredentialReasons);
        Assert.Equal("runtime", File.ReadAllText(Path.Combine(_workspace.GameDirectory, "dotnet", "coreclr.dll")));
    }

    [Fact]
    public async Task RepairAsksForSteamOnlyWhenGameFilesAreDamaged()
    {
        await RunAsync(Config);
        _steam.CredentialReasons.Clear();
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, "SyntheticGame_Data", "level0"), "damaged");

        var result = await RunAsync(Config, verifyEverything: true);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("1 game files", Assert.Single(_steam.CredentialReasons), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://downloads.test/depotdownloader", SetupStep.GameFiles)]
    [InlineData("https://downloads.test/bepinex", SetupStep.BepInEx)]
    [InlineData("https://unity.test/2021.3.99.zip", SetupStep.BepInEx)]
    [InlineData("https://downloads.test/redirector", SetupStep.Redirector)]
    public async Task TamperedDownloadStopsSetup(string url, SetupStep expectedStep)
    {
        _http.Bytes(url, "not the pinned file"u8.ToArray());

        var result = await RunAsync(Config);

        Assert.False(result.Succeeded);
        Assert.Equal(expectedStep, result.FailedStep);
        Assert.False(File.Exists(Path.Combine(_workspace.GameDirectory, "BepInEx", "plugins", "RecNetPlugin.dll")));
    }

    [Fact]
    public async Task UnpinnedUnityVersionStopsSetup()
    {
        _manifest = _manifest with { UnityLibraries = _manifest.UnityLibraries with { Pins = [] } };

        var result = await RunAsync(Config);

        Assert.Equal(SetupStep.BepInEx, result.FailedStep);
        Assert.Contains(SyntheticGame.UnityVersion, result.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_workspace.GameDirectory, "winhttp.dll")));
    }

    [Fact]
    public async Task BepInExIsPreventedFromDownloadingUnverifiedFiles()
    {
        await RunAsync(Config);

        var settings = BepInExConfigFile.Read(File.ReadAllText(SetupInspector.GetBepInExConfigPath(_workspace.GameDirectory)));

        Assert.Equal("", settings[("IL2CPP", "UnityBaseLibrariesSource")]);
        Assert.True(File.Exists(Path.Combine(_workspace.GameDirectory, "BepInEx", "unity-libs", "UnityEngine.CoreModule.dll")));
    }

    [Fact]
    public async Task FolderWithOtherFilesIsLeftAlone()
    {
        var photo = _workspace.Write("game/holiday-photo.jpg", "x");

        var result = await RunAsync(Config);

        Assert.Equal(SetupStep.GameFiles, result.FailedStep);
        Assert.True(File.Exists(photo));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task ServerThatIsNotReadyStillGetsEverythingInstalled()
    {
        var waiting = Config with { Photon = new PhotonSettings() };

        var result = await RunAsync(waiting);
        var report = await Inspector().InspectAsync(waiting);

        Assert.Equal(SetupStep.Configuration, result.FailedStep);
        Assert.Equal("Multiplayer setup in progress on server.", result.Message);
        Assert.True(report.IsInstalled);
        Assert.False(report.IsReady);

        await new GameLauncher(_manifest, Inspector(), _log).SyncSettingsAsync(Config);
        Assert.True((await Inspector().InspectAsync(Config)).IsReady);
    }

    [Fact]
    public async Task OverallProgressOnlyMovesForwardAndFinishes()
    {
        await RunAsync(Config);

        var overall = _progress.Select(update => update.Overall).ToArray();
        Assert.Equal(overall.Order(), overall);
        Assert.Equal(1, overall[^1], 6);
        Assert.Contains(_progress, update => update.Activity == InstallActivity.DownloadingGame);
        Assert.True(_progress.Last(update => update.Activity == InstallActivity.Preparing).Overall < 0.05);
    }

    [Fact]
    public async Task MissingServerAddressStopsAtConfiguration()
    {
        var result = await RunAsync(Config with { ServerUrl = "" });

        Assert.Equal(SetupStep.Configuration, result.FailedStep);
    }

    [Fact]
    public async Task UnexpectedPluginsAreListed()
    {
        await RunAsync(Config);
        _workspace.Write("game/BepInEx/plugins/Extra/Unknown.dll", "x");

        var unexpected = await Components().FindUnexpectedLibrariesAsync(_manifest, _workspace.GameDirectory);

        Assert.Equal(["BepInEx/plugins/Extra/Unknown.dll"], unexpected);
    }

    [Fact]
    public async Task ArchiveComponentIsNotCalledVerifiedWithoutItsPinnedCopy()
    {
        await RunAsync(Config);
        Directory.Delete(_workspace.Paths.ComponentCache, recursive: true);

        var trust = await Components().InspectAsync(_manifest.BepInEx, _workspace.GameDirectory);

        Assert.Equal(TrustState.CannotVerify, trust.State);
    }

    [Fact]
    public async Task LaunchIsRefusedWhenAComponentWasModified()
    {
        await RunAsync(Config);
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, "winhttp.dll"), "malware");
        var launcher = new GameLauncher(_manifest, Inspector(), _log);

        await Assert.ThrowsAsync<LithiumLauncher.Core.LauncherException>(() => launcher.StartAsync(Config));
    }

    [Theory]
    [InlineData(LaunchMode.VR, "+mode:vr")]
    [InlineData(LaunchMode.Screen, "+mode:screen")]
    public void LaunchUsesTheSelectedModeAndCustomFlags(LaunchMode mode, string expected)
    {
        var launcher = new GameLauncher(_manifest, Inspector(), _log);
        var executable = Path.Combine(_workspace.GameDirectory, SyntheticGame.ExecutableName);

        var start = launcher.BuildStartInfo(Config with { LaunchMode = mode, CustomLaunchFlags = "-screen-width 1920" }, executable);

        Assert.Equal([expected, "-screen-width", "1920"], start.ArgumentList);
        Assert.Equal("471710", start.Environment["SteamAppId"]);
        Assert.Equal(_workspace.GameDirectory, start.WorkingDirectory);
    }

    public void Dispose() => _workspace.Dispose();

    private ComponentStore Store() => new(_http.CreateClient(), _workspace.Paths);

    private ComponentInspector Components() => new(Store());

    private SetupInspector Inspector() => new(_manifest, Components());

    private Task<InstallResult> RunAsync(LauncherConfig config, bool verifyEverything = false)
    {
        var pipeline = new InstallPipeline(
            _manifest,
            Store(),
            Components(),
            Inspector(),
            new DepotDownloaderRunner(_manifest.Game, _workspace.Paths, _log),
            _workspace.Paths,
            _log);
        return pipeline.RunAsync(config, verifyEverything, _steam, new Recorder(_progress));
    }

    private sealed class Recorder(List<InstallProgress> updates) : IProgress<InstallProgress>
    {
        public void Report(InstallProgress value)
        {
            lock (updates)
            {
                updates.Add(value);
            }
        }
    }
}
