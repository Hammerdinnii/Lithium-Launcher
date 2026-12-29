using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Trust;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class GameWatcherTests : IDisposable
{
    private const string HealthyLog = """
        [Message: Preloader] BepInEx 6.0.0-be.785 - RecRoom (12/28/2026 9:00:00 AM)
        [Message: Preloader] Built from commit 6abdba47eeebe08552282e7a58ef0f4a9ab60b62
        [Info   :   BepInEx] System platform: Windows 11 64-bit
        [Info   :   BepInEx] Running under Unity 2020.3.33f1
        [Info   :InteropManager] Generating interop assemblies
        [Info   : Preloader] 0 patcher plugins loaded
        [Message:AssemblyPatcher] Executing 0 patch(es)
        [Message:   BepInEx] Chainloader initialized
        [Info   :   BepInEx] 1 plugin to load
        [Info   :   BepInEx] Loading [RecNet Plugin 1.0.0]
        [Message:   BepInEx] Chainloader startup complete
        [Info   :RecNet Plugin] [DUID-PROBE] get APP_EXIT_STATE = "ReadyForExit"
        [Warning:RecNet Plugin] [SIG] signature verification disabled — RSA verify forced to true
        [Info   :RecNet Plugin] [UNITY-TELEMETRY] switches refused after 5 attempts — PerformanceReporting.enabled=True
        """;

    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly StubGame _game = new();
    private readonly List<GameProblem> _reported = [];

    public GameWatcherTests() => Directory.CreateDirectory(Path.Combine(_workspace.GameDirectory, "BepInEx"));

    [Theory]
    [InlineData("[Fatal  :   BepInEx] Unhandled exception during startup", GameProblemKind.LoaderFailed)]
    [InlineData("[Error  :   BepInEx] Unable to execute IL2CPP chainloader, no plugins will be loaded", GameProblemKind.LoaderFailed)]
    [InlineData("[Error  :InteropManager] Failed to generate Il2Cpp interop assemblies: System.IO.IOException", GameProblemKind.LoaderFailed)]
    [InlineData("[Error  :   BepInEx] Error occurred loading plugins: System.Exception", GameProblemKind.LoaderFailed)]
    [InlineData("[Error  :   BepInEx] Error loading [RecNet Plugin 1.0.0]: System.TypeLoadException", GameProblemKind.ConnectorFailed)]
    [InlineData("[Error  :   BepInEx] Could not load [RecNet Plugin 1.0.0] because it has missing dependencies", GameProblemKind.ConnectorFailed)]
    [InlineData("[Warning:   BepInEx] Skipping [RecNet Plugin 1.0.0] because it has a dependency that was not loaded", GameProblemKind.ConnectorFailed)]
    [InlineData("[Message:   BepInEx] Chainloader startup complete", GameProblemKind.ConnectorMissing)]
    public void FatalLinesAreRecognized(string line, GameProblemKind expected) => Assert.Equal(expected, Scan(line).Finding);

    [Theory]
    [InlineData("[Error  :   BepInEx] Error loading [Some Other Mod 2.0]: System.Exception")]
    [InlineData("[Error  :Il2CppInterop] Class::Init signatures have been exhausted")]
    [InlineData("[Warning:Il2CppInterop] Unsupported return type")]
    [InlineData("[Error  :Some Other Mod] Fatal: Unable to execute IL2CPP chainloader")]
    [InlineData("[Info   :   BepInEx] Loading [RecNet Plugin 1.0.0]")]
    [InlineData("Fatal error in a line without a header")]
    [InlineData("")]
    public void HarmlessLinesAreIgnored(string line)
    {
        var scanner = Scan(line);

        Assert.Null(scanner.Finding);
        Assert.Equal(0, scanner.ConnectionErrors);
        Assert.False(scanner.MentionsVrTrouble);
    }

    [Fact]
    public void HealthyStartHasNoFinding() => Assert.Null(Scan(HealthyLog.Split('\n')).Finding);

    [Theory]
    [InlineData("[Warning:RecNet Plugin] [HTTP] <- https://play.lithium.test/api NO RESPONSE (state=ConnectionTimedOut)")]
    [InlineData("[Error  :RecNet Plugin] System.Net.Sockets.SocketException: No such host is known")]
    [InlineData("[Error  :     Unity] Curl error 7: Cannot connect to destination host")]
    public void ConnectionErrorsAreCounted(string line) => Assert.Equal(2, Scan(line, line).ConnectionErrors);

    [Theory]
    [InlineData("[Error  :     Unity] VRInitError_Init_HmdNotFound")]
    [InlineData("[Error  :     Unity] Failed to initialize OpenVR")]
    [InlineData("[Error  :     Unity] XR_ERROR_RUNTIME_UNAVAILABLE")]
    public void VrErrorsAreNoticed(string line) => Assert.True(Scan(line).MentionsVrTrouble);

    [Theory]
    [InlineData("[03:50:45] [180] [7.9421] [Warning] [Unity | Warning] System.Net.Sockets.SocketException (0x80004005): Connection refused")]
    [InlineData("[03:50:51] [1573] [13.9578] [Error] [Error] Failed to connect to RecNet (error code: notebook)")]
    public void ConnectionErrorsInTheUnityLogAreCounted(string line) => Assert.Equal(1, ScanUnity(line).ConnectionErrors);

    [Theory]
    [InlineData("[XR] [OpenVR] [ERROR] VR_Init initError: VRInitError_Init_HmdNotFound")]
    [InlineData("[04:01:48] [1] [5.0646] [Error] [Unity | Error] <b>[OpenVR]</b> Could not initialize OpenVR. Error code: Init_HmdNotFound")]
    [InlineData("[04:01:48] [1] [5.0663] [Error] [Error] Unable to start VR Subsystem!")]
    public void VrErrorsInTheUnityLogAreNoticed(string line) => Assert.True(ScanUnity(line).MentionsVrTrouble);

    [Theory]
    [InlineData("[Subsystems] 1 'displays' descriptors matched in UnitySubsystems/OculusXRPlugin/UnitySubsystemsManifest.json")]
    [InlineData("[XR] [OpenVR] Starting Initialize")]
    [InlineData("[XR] [OpenVR] VR_Init initError: VRInitError_None")]
    [InlineData("[03:54:06] [47710] [612.0514] [Error] [Unity | Error] RecNet login failed. StatusCode: 400, Error: Login failed. Please try again.")]
    [InlineData("[04:02:10] [4576] [27.4980] [Log] [Unity] [EAC] Tearing down and releasing runtime")]
    public void OrdinaryUnityLinesAreIgnored(string line)
    {
        var scanner = ScanUnity(line);

        Assert.Null(scanner.Finding);
        Assert.Equal(0, scanner.ConnectionErrors);
        Assert.False(scanner.MentionsVrTrouble);
    }

    [Fact]
    public async Task HeadsetMissingFromTheUnityLogIsReportedWhileTheGameRuns()
    {
        var unity = Path.Combine(_workspace.Root, "Player.log");
        var watching = WatchAsync(mode: LaunchMode.VR, logs: GameLogs.Begin(_workspace.GameDirectory, unity));
        WriteLog(HealthyLog);
        File.WriteAllText(unity, "[XR] [OpenVR] [ERROR] VR_Init initError: VRInitError_Init_HmdNotFound\n");
        await AppHarness.WaitForAsync(() => _reported.Count > 0);

        var problem = Assert.Single(_reported);
        Assert.Equal(GameProblemKind.VrNotReady, problem.Kind);
        Assert.Contains("runs without VR", problem.Message, StringComparison.Ordinal);
        _game.Exit(0);
        await watching;
    }

    [Fact]
    public async Task UnityLogFromAnEarlierSessionIsNotRead()
    {
        var unity = _workspace.Write("Player.log", "Failed to connect to RecNet\n");
        File.SetLastWriteTimeUtc(unity, DateTime.UtcNow.AddMinutes(-5));
        var logs = GameLogs.Begin(_workspace.GameDirectory, unity);

        Assert.Empty(logs.ReadNewUnityLines(gameHasClosed: false));

        await Task.Delay(30);
        File.WriteAllText(unity, "new session\n");
        Assert.Equal(["new session"], logs.ReadNewUnityLines(gameHasClosed: false));
    }

    [Fact]
    public void UnityLogIsReadWhenTheFileClockIsSlightlyBehind()
    {
        var started = DateTime.UtcNow;
        var unity = Path.Combine(_workspace.Root, "Player.log");
        var logs = GameLogs.Begin(_workspace.GameDirectory, unity);
        File.WriteAllText(unity, "new session\n");
        File.SetLastWriteTimeUtc(unity, started.AddMilliseconds(-20));

        Assert.Equal(["new session"], logs.ReadNewUnityLines(gameHasClosed: false));
    }

    [Theory]
    [InlineData("Example Studio\nExample Game", true)]
    [InlineData("Example Studio\r\nExample Game\r\n", true)]
    [InlineData("Example Studio", false)]
    [InlineData("..\nExample Game", false)]
    [InlineData("Example/../../Studio\nExample Game", false)]
    [InlineData("", false)]
    public void UnityLogIsFoundThroughTheNamesInTheGameFolder(string names, bool isFound)
    {
        _workspace.Write("game/Game_Data/app.info", names);

        var path = UnityLog.FindPath(Path.Combine(_workspace.GameDirectory, "Game.exe"), _workspace.Root);

        Assert.Equal(isFound ? Path.Combine(_workspace.Root, "Example Studio", "Example Game", "Player.log") : null, path);
    }

    [Fact]
    public void UnityLogIsOptional() =>
        Assert.Null(UnityLog.FindPath(Path.Combine(_workspace.GameDirectory, "Game.exe"), _workspace.Root));

    [Fact]
    public async Task CrashInTheFirstSecondsIsReported()
    {
        _game.Exit(unchecked((int)0xC0000005));

        var summary = await WatchAsync();

        var problem = Assert.Single(_reported);
        Assert.Equal(GameProblemKind.Crashed, problem.Kind);
        Assert.Equal("Rec Room closed right after it started", problem.Title);
        Assert.Contains("0xC0000005", problem.Message, StringComparison.Ordinal);
        Assert.Equal(problem, summary.Problem);
        Assert.Contains(_log.Lines, line => line.StartsWith("launch: Crashed.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NormalCloseIsNotAProblem()
    {
        WriteLog(HealthyLog);
        _game.Exit(0);

        Assert.Null((await WatchAsync()).Problem);
        Assert.Empty(_reported);
    }

    [Fact]
    public async Task LateCrashAloneIsNotReported()
    {
        var watching = WatchAsync(options: Options with { EarlyExit = TimeSpan.FromMilliseconds(1) });
        WriteLog(HealthyLog);
        await Task.Delay(50);
        _game.Exit(1);

        Assert.Null((await watching).Problem);
    }

    [Fact]
    public async Task FatalLogLineIsReportedWhileTheGameStillRuns()
    {
        var watching = WatchAsync();
        WriteLog("[Error  :   BepInEx] Error loading [RecNet Plugin 1.0.0]: System.TypeLoadException\n");
        await AppHarness.WaitForAsync(() => _reported.Count > 0);

        var problem = Assert.Single(_reported);
        Assert.Equal(GameProblemKind.ConnectorFailed, problem.Kind);
        Assert.Contains("Close Rec Room, then click Repair Game Files.", problem.Message, StringComparison.Ordinal);

        _game.Exit(0);
        Assert.Equal(GameProblemKind.ConnectorFailed, (await watching).Problem!.Kind);
        Assert.Single(_reported);
    }

    [Fact]
    public async Task FatalLogCountsEvenWhenTheGameClosesWithCodeZero()
    {
        var logs = GameLogs.Begin(_workspace.GameDirectory);
        WriteLog("[Fatal  :   BepInEx] Startup failed");
        _game.Exit(0);

        var problem = (await WatchAsync(logs: logs)).Problem;

        Assert.Equal(GameProblemKind.LoaderFailed, problem!.Kind);
        Assert.Equal("Rec Room ran into a problem", problem.Title);
    }

    [Fact]
    public async Task OldLogsAreKeptAsideAndNeverBlamed()
    {
        WriteLog("[Fatal  :   BepInEx] From the last session");
        _workspace.Write("game/preloader_20261227_101112_123.log", "old failure");
        _game.Exit(0);

        Assert.Null((await WatchAsync()).Problem);
        Assert.Contains("From the last session", File.ReadAllText(Path.Combine(_workspace.GameDirectory, "BepInEx", GameLogs.PreviousName)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NewLoaderCrashFileIsReported()
    {
        var logs = GameLogs.Begin(_workspace.GameDirectory);
        _workspace.Write("game/preloader_20261228_101112_123.log", "System.Exception");
        _game.Exit(0);

        Assert.Equal(GameProblemKind.LoaderFailed, (await WatchAsync(logs: logs)).Problem!.Kind);
    }

    [Fact]
    public async Task MissingFilesExplainACrashBeforeAnythingElse()
    {
        _game.Exit(1);

        var problem = (await WatchAsync(new GameChecks
        {
            FindMissingFiles = _ => Task.FromResult<QuarantineReport?>(new QuarantineReport(["BepInEx/plugins/RecNetPlugin.dll"])),
            IsServerReachable = _ => Task.FromResult<bool?>(false)
        })).Problem;

        Assert.Equal(GameProblemKind.FilesMissing, problem!.Kind);
        Assert.Contains("RecNetPlugin.dll was installed but is gone now.", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnreachableServerExplainsAFastCrash()
    {
        _game.Exit(1);

        var problem = (await WatchAsync(new GameChecks { IsServerReachable = _ => Task.FromResult<bool?>(false) })).Problem;

        Assert.Equal(GameProblemKind.ServerUnreachable, problem!.Kind);
        Assert.Contains("cannot be reached", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConnectionErrorsCountOnlyWhenTheServerIsReallyDown()
    {
        var reachable = true;
        var checks = 0;
        var watching = WatchAsync(
            new GameChecks
            {
                IsServerReachable = _ =>
                {
                    checks++;
                    return Task.FromResult<bool?>(reachable);
                }
            },
            Options with { ServerRecheck = TimeSpan.Zero });
        WriteLog(HealthyLog + "\n[Error  :RecNet Plugin] SocketException: No connection could be made\n");
        await AppHarness.WaitForAsync(() => checks == 1);
        await Task.Delay(60);
        Assert.Equal(1, checks);
        Assert.Empty(_reported);

        reachable = false;
        File.AppendAllText(GameLogs.GetPath(_workspace.GameDirectory), "[Error  :RecNet Plugin] SocketException: No connection could be made\n");
        await AppHarness.WaitForAsync(() => _reported.Count > 0);

        Assert.Equal(GameProblemKind.ServerUnreachable, Assert.Single(_reported).Kind);
        _game.Exit(0);
        await watching;
    }

    [Theory]
    [InlineData(false, GameProblemKind.SteamVrMissing, "SteamVR was not found")]
    [InlineData(true, GameProblemKind.VrNotReady, "Connect your headset")]
    [InlineData(null, GameProblemKind.VrNotReady, "Connect your headset")]
    public async Task VrCrashPointsAtTheVrSoftware(bool? installed, GameProblemKind expected, string text)
    {
        _game.Exit(1);

        var problem = (await WatchAsync(new GameChecks { IsSteamVrInstalled = () => installed }, mode: LaunchMode.VR)).Problem;

        Assert.Equal(expected, problem!.Kind);
        Assert.Contains(text, problem.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0xC0000135)]
    [InlineData(0xC0000139)]
    [InlineData(0xC000007B)]
    public async Task MissingWindowsComponentIsNamed(uint code)
    {
        _game.Exit(unchecked((int)code));

        var problem = (await WatchAsync(new GameChecks { IsSteamVrInstalled = () => false }, mode: LaunchMode.VR)).Problem;

        Assert.Equal(GameProblemKind.WindowsComponentMissing, problem!.Kind);
        Assert.Contains("Visual C++", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnreadableFilesDoNotHideTheCrash()
    {
        _game.Exit(1);

        var problem = (await WatchAsync(new GameChecks { FindMissingFiles = _ => throw new IOException("gone") })).Problem;

        Assert.Equal(GameProblemKind.Crashed, problem!.Kind);
    }

    [Fact]
    public async Task ClosingTheLauncherStopsTheWatchQuietly()
    {
        using var closing = new CancellationTokenSource();
        var watching = WatchAsync(cancellationToken: closing.Token);

        await closing.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watching);
        Assert.Empty(_reported);
    }

    [Fact]
    public void LogIsReadInPiecesWithoutSplittingLinesOrLetters()
    {
        var logs = GameLogs.Begin(_workspace.GameDirectory);
        var path = GameLogs.GetPath(_workspace.GameDirectory);
        var text = System.Text.Encoding.UTF8.GetBytes("first\r\nZoë\nlast");
        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        var lines = new List<string>();
        foreach (var value in text)
        {
            writer.WriteByte(value);
            writer.Flush();
            lines.AddRange(logs.ReadNewLines(gameHasClosed: false));
        }

        Assert.Equal(["first", "Zoë"], lines);
        Assert.Equal(["last"], logs.ReadNewLines(gameHasClosed: true));
    }

    [Fact]
    public void EveryProblemUsesPlainWords()
    {
        foreach (var kind in Enum.GetValues<GameProblemKind>())
        {
            var problem = GameProblem.Explain(new GameEvidence
            {
                LogFinding = kind == GameProblemKind.FilesMissing ? null : kind,
                Missing = kind == GameProblemKind.FilesMissing ? new QuarantineReport(["winhttp.dll", "BepInEx.dll"]) : null,
                ExitCode = 1
            });

            Assert.Equal(kind, problem.Kind);
            Assert.EndsWith(".", problem.Message, StringComparison.Ordinal);
            foreach (var jargon in new[] { "IL2CPP", "chainloader", "redirector", "Photon", "exit code" })
            {
                Assert.DoesNotContain(jargon, problem.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    public void Dispose() => _workspace.Dispose();

    private static GameWatchOptions Options { get; } = new() { PollInterval = TimeSpan.FromMilliseconds(10) };

    private static GameLogScanner Scan(params string[] lines)
    {
        var scanner = new GameLogScanner();
        scanner.Read(lines);
        return scanner;
    }

    private static GameLogScanner ScanUnity(params string[] lines)
    {
        var scanner = new GameLogScanner();
        scanner.ReadUnity(lines);
        return scanner;
    }

    [Fact]
    public async Task FirstLaunchIsReportedOnceWhenTheModFilesAreFinished()
    {
        var prepared = new List<TimeSpan>();
        var watching = WatchAsync(isFirstLaunch: true, prepared: prepared);
        _workspace.Write("game/BepInEx/interop/Assembly-CSharp.dll", "half");
        await Task.Delay(100);
        Assert.Empty(prepared);

        _workspace.Write("game/BepInEx/interop/assembly-hash.txt", "0123456789abcdef0123456789abcdef");
        await AppHarness.WaitForAsync(() => prepared.Count > 0);
        await Task.Delay(100);
        _game.Exit(0);
        await watching;

        Assert.Single(prepared);
        Assert.Single(_log.Lines, line => line.Contains("the first start finished its setup", StringComparison.Ordinal));
        Assert.Empty(_reported);
    }

    [Fact]
    public async Task LaterLaunchesReportNoFirstLaunch()
    {
        var prepared = new List<TimeSpan>();
        _workspace.Write("game/BepInEx/interop/assembly-hash.txt", "0123456789abcdef0123456789abcdef");
        var watching = WatchAsync(prepared: prepared);
        await Task.Delay(100);
        _game.Exit(0);
        await watching;

        Assert.Empty(prepared);
        Assert.DoesNotContain(_log.Lines, line => line.Contains("first start", StringComparison.Ordinal));
    }

    private void WriteLog(string text) => File.WriteAllText(GameLogs.GetPath(_workspace.GameDirectory), text);

    private Task<GameSessionSummary> WatchAsync(
        GameChecks? checks = null,
        GameWatchOptions? options = null,
        LaunchMode mode = LaunchMode.Screen,
        GameLogs? logs = null,
        bool isFirstLaunch = false,
        List<TimeSpan>? prepared = null,
        CancellationToken cancellationToken = default) => new GameWatcher(_log, options ?? Options).WatchAsync(
            new GameSession(_game, _workspace.GameDirectory, mode, logs ?? GameLogs.Begin(_workspace.GameDirectory), isFirstLaunch),
            checks ?? new GameChecks(),
            new Collector<GameProblem>(_reported),
            new Collector<TimeSpan>(prepared ?? []),
            cancellationToken);

    private sealed class Collector<T>(List<T> items) : IProgress<T>
    {
        public void Report(T value) => items.Add(value);
    }
}
