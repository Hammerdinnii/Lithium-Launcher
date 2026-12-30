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
    private StubSteam _steam = new("player_one", "correct-horse-battery");
    private readonly List<InstallProgress> _progress = [];
    private readonly StubStorage _storage = new();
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
        Assert.StartsWith("1 game file is missing or damaged. Sign in to Steam to repair it.", Assert.Single(_steam.CredentialReasons), StringComparison.Ordinal);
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
    public async Task CheckingAFinishedInstallFillsTheBar()
    {
        await RunAsync(Config);
        _progress.Clear();

        await RunAsync(Config, verifyEverything: true);

        var overall = _progress.Select(update => update.Overall).ToArray();
        Assert.Equal(overall.Order(), overall);
        Assert.True(_progress.Last(update => update.Activity == InstallActivity.CheckingGame).Overall > 0.85);
        Assert.Equal(1, overall[^1], 6);
    }

    [Fact]
    public async Task DownloadAfterAFailedCheckStartsTheBarAgain()
    {
        await RunAsync(Config);
        _progress.Clear();
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, "SyntheticGame_Data", "level0"), "damaged");

        var result = await RunAsync(Config, verifyEverything: true);

        Assert.True(result.Succeeded, result.Message);
        Assert.True(_progress.Last(update => update.Activity == InstallActivity.Preparing).Overall < 0.05);
        Assert.Contains(_progress, update => update.Activity == InstallActivity.DownloadingGame);
        Assert.Equal(1, _progress[^1].Overall, 6);
    }

    [Fact]
    public async Task KnownDamageIsCheckedAgainWithoutAskingForIt()
    {
        await RunAsync(Config);
        var file = Path.Combine(_workspace.GameDirectory, "SyntheticGame_Data", "level0");
        var original = File.ReadAllBytes(file);
        File.WriteAllText(file, "damaged");
        _steam = new StubSteam("player_one", "wrong-password-1");
        Assert.False((await RunAsync(Config, verifyEverything: true)).Succeeded);

        Assert.False((await RunAsync(Config)).Succeeded);
        Assert.Equal(2, _steam.CredentialReasons.Count);

        File.WriteAllBytes(file, original);
        Assert.True((await RunAsync(Config)).Succeeded);
        Assert.Equal(2, _steam.CredentialReasons.Count);
        Assert.Null((await Inspector().InspectAsync(Config)).GameFileProblem);
    }

    [Fact]
    public async Task FullDiskIsReportedBeforeSteamIsAsked()
    {
        _storage.FreeBytes = 3 * InstallPreflight.Gigabyte;

        var result = await RunAsync(Config);

        Assert.Equal(SetupStep.GameFiles, result.FailedStep);
        Assert.Contains("not enough free space on drive C:", result.Message, StringComparison.Ordinal);
        Assert.Empty(_steam.CredentialReasons);
        Assert.Empty(_http.Requests);
        Assert.False(Directory.Exists(_workspace.GameDirectory));
    }

    [Fact]
    public async Task ProtectedFolderIsReportedBeforeSteamIsAsked()
    {
        _storage.WriteError = new UnauthorizedAccessException();

        var result = await RunAsync(Config);

        Assert.Equal(SetupStep.GameFiles, result.FailedStep);
        Assert.Contains("not allowed to save files", result.Message, StringComparison.Ordinal);
        Assert.Empty(_steam.CredentialReasons);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task FinishedInstallCanBeCheckedOnAFullDisk()
    {
        await RunAsync(Config);
        _storage.FreeBytes = 0;

        var result = await RunAsync(Config, verifyEverything: true);

        Assert.True(result.Succeeded, result.Message);
    }

    [Fact]
    public async Task SteamProblemReachesThePlayerInPlainWords()
    {
        _steam = new StubSteam("throttled", "correct-horse-battery");

        var result = await RunAsync(Config);

        Assert.Equal(SteamProblem.For(SteamProblemKind.RateLimited).Message, result.Message);
        Assert.Contains(_log.Lines, line => line.Contains("RateLimitExceeded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnclearFailureOnAFullDiskIsCalledAFullDisk()
    {
        _steam = new StubSteam("mystery", "correct-horse-battery");
        _storage.FreeBytes = 20 * InstallPreflight.Gigabyte;
        var updates = new Recorder(_progress, update => _storage.FreeBytes = update.Activity == InstallActivity.DownloadingGame ? 0 : _storage.FreeBytes);

        var result = await RunAsync(Config, progress: updates);

        Assert.Equal(SteamProblem.For(SteamProblemKind.DiskFull).Message, result.Message);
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
    public async Task TemporaryToolsThatAreStillInUseAreRemovedOnceTheyAreFree()
    {
        var tool = _workspace.Write("app/tool-sessions/old/DepotDownloader.exe", "x");
        var inUse = new FileStream(tool, FileMode.Open, FileAccess.Read, FileShare.Read);
        var cleaning = Pipeline().CleanToolSessionsAsync();
        await Task.Delay(600);
        await inUse.DisposeAsync();

        await cleaning;

        Assert.False(Directory.Exists(_workspace.Paths.ToolSessions));
        Assert.DoesNotContain(_log.Lines, line => line.Contains("temporary tool files", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancelledSignInIsNotAnError()
    {
        _steam = new StubSteam("guard_app", "correct-horse-battery", [null]);

        var result = await RunAsync(Config);

        Assert.False(result.Succeeded);
        Assert.True(result.WasCancelled);
        Assert.Contains("cancelled", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(740, "administrator")]
    [InlineData(225, "antivirus")]
    [InlineData(4551, "antivirus")]
    [InlineData(193, "Repair")]
    public void RefusedGameStartsAreExplained(int windowsError, string expected) =>
        Assert.Contains(expected, GameLauncher.DescribeStartError(windowsError), StringComparison.Ordinal);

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

    private QuarantineDetector Quarantine() => new(_manifest, Store());

    private SetupInspector Inspector() => new(_manifest, Components(), Quarantine());

    private InstallPipeline Pipeline() => new(
        _manifest,
        Store(),
        Components(),
        Inspector(),
        new DepotDownloaderRunner(_manifest.Game, _workspace.Paths, _log),
        new InstallPreflight(_manifest.Game, _workspace.Paths, _storage),
        Quarantine(),
        _workspace.Paths,
        _log);

    private Task<InstallResult> RunAsync(LauncherConfig config, bool verifyEverything = false, IProgress<InstallProgress>? progress = null) =>
        Pipeline().RunAsync(config, verifyEverything, _steam, progress ?? new Recorder(_progress));

    private sealed class Recorder(List<InstallProgress> updates, Action<InstallProgress>? onUpdate = null) : IProgress<InstallProgress>
    {
        public void Report(InstallProgress value)
        {
            lock (updates)
            {
                updates.Add(value);
            }

            onUpdate?.Invoke(value);
        }
    }
}
