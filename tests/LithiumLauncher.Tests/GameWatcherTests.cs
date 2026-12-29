using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Trust;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class GameWatcherTests : IDisposable
{
    private const string HealthyLog = """
        [Message:   BepInEx] BepInEx 6.0.0-be.785 - Rec Room
        [Info   :   BepInEx] System platform: Windows 11 64-bit
        [Message:   BepInEx] Chainloader initialized
        [Info   :   BepInEx] 1 plugin to load
        [Info   :   BepInEx] Loading [RecNet Plugin 1.0.0]
        [Info   :RecNet Plugin] Redirecting requests
        [Message:   BepInEx] Chainloader startup complete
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
    [InlineData(false, GameProblemKind.VrRuntimeMissing, "No VR software was found")]
    [InlineData(true, GameProblemKind.VrNotReady, "Connect your headset")]
    [InlineData(null, GameProblemKind.VrNotReady, "Connect your headset")]
    public async Task VrCrashPointsAtTheVrSoftware(bool? installed, GameProblemKind expected, string text)
    {
        _game.Exit(1);

        var problem = (await WatchAsync(new GameChecks { IsVrRuntimeInstalled = () => installed }, mode: LaunchMode.VR)).Problem;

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

        var problem = (await WatchAsync(new GameChecks { IsVrRuntimeInstalled = () => false }, mode: LaunchMode.VR)).Problem;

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

    private void WriteLog(string text) => File.WriteAllText(GameLogs.GetPath(_workspace.GameDirectory), text);

    private Task<GameSessionSummary> WatchAsync(
        GameChecks? checks = null,
        GameWatchOptions? options = null,
        LaunchMode mode = LaunchMode.Screen,
        GameLogs? logs = null,
        CancellationToken cancellationToken = default) => new GameWatcher(_log, options ?? Options).WatchAsync(
            new GameSession(_game, _workspace.GameDirectory, mode, logs ?? GameLogs.Begin(_workspace.GameDirectory)),
            checks ?? new GameChecks(),
            new Collector(_reported),
            cancellationToken);

    private sealed class Collector(List<GameProblem> problems) : IProgress<GameProblem>
    {
        public void Report(GameProblem value) => problems.Add(value);
    }
}
