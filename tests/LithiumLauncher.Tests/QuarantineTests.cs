using FakeDepotDownloader;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Core.Trust;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class QuarantineTests : IDisposable
{
    private const string Redirector = "BepInEx/plugins/RecNetPlugin.dll";

    private readonly TestWorkspace _workspace = new();
    private readonly ComponentManifest _manifest;
    private readonly ComponentStore _store;
    private readonly QuarantineDetector _detector;
    private readonly SetupInspector _inspector;

    public QuarantineTests()
    {
        (_manifest, var http) = TestComponents.CreateCatalog();
        _store = new ComponentStore(http.CreateClient(), _workspace.Paths);
        _detector = new QuarantineDetector(_manifest, _store);
        _inspector = new SetupInspector(_manifest, new ComponentInspector(_store), _detector);
        SyntheticGame.Write(_workspace.GameDirectory);
    }

    [Theory]
    [InlineData("winhttp.dll", SetupStep.BepInEx)]
    [InlineData("BepInEx/core/BepInEx.Core.dll", SetupStep.BepInEx)]
    [InlineData("dotnet/coreclr.dll", SetupStep.BepInEx)]
    [InlineData(Redirector, SetupStep.Redirector)]
    public async Task RemovedLibraryIsNamedAndBlocksPlay(string file, SetupStep step)
    {
        await InstallAsync();
        Assert.Null(await DetectAsync());
        File.Delete(Path.Combine(_workspace.GameDirectory, file));

        var report = await _inspector.InspectAsync(TestComponents.Config(_workspace.GameDirectory));

        Assert.Equal([file], report.Quarantine?.Files);
        Assert.False(report.IsReady);
        Assert.Equal(SetupState.NeedsAttention, report.Get(step).State);
        Assert.StartsWith(Path.GetFileName(file) + " was installed but is gone now.", report.Get(step).Message, StringComparison.Ordinal);
        Assert.Contains("Protection history", report.Quarantine!.Summary, StringComparison.Ordinal);
        var launcher = new GameLauncher(_manifest, _inspector, new RecordingLog());
        var refused = await Assert.ThrowsAsync<LauncherException>(() => launcher.StartAsync(TestComponents.Config(_workspace.GameDirectory)));
        Assert.Equal(report.Quarantine.Summary, refused.Message);
    }

    [Fact]
    public async Task SeveralRemovedFilesAreCounted()
    {
        await InstallAsync();
        File.Delete(Path.Combine(_workspace.GameDirectory, "winhttp.dll"));
        File.Delete(Path.Combine(_workspace.GameDirectory, Redirector));

        var report = await DetectAsync();

        Assert.Equal(2, report?.Files.Count);
        Assert.StartsWith("2 LithiumRR files were installed but are gone now.", report!.Summary, StringComparison.Ordinal);
        Assert.Contains("and 1 more file were installed", report.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepairPutsRemovedFilesBack()
    {
        await InstallAsync();
        File.Delete(Path.Combine(_workspace.GameDirectory, "winhttp.dll"));

        await InstallAsync();

        Assert.Null(await DetectAsync());
        Assert.True(File.Exists(Path.Combine(_workspace.GameDirectory, "winhttp.dll")));
    }

    [Fact]
    public async Task GameWithoutTheAddedFilesIsNotBlamedOnAntivirus()
    {
        Assert.Null(await DetectAsync());
        Assert.Null((await _inspector.InspectAsync(TestComponents.Config(_workspace.GameDirectory))).Quarantine);
    }

    [Fact]
    public async Task InterruptedInstallIsNotBlamedOnAntivirus()
    {
        _workspace.Write("game/winhttp.dll", "proxy");
        _workspace.Write("game/BepInEx/core/BepInEx.Core.dll", "core");

        Assert.Null(await DetectAsync());
    }

    [Fact]
    public async Task InstallFromAnOlderLauncherIsRecognised()
    {
        await InstallAsync();
        File.Delete(InstallReceipt.GetPath(_workspace.GameDirectory));
        File.Delete(Path.Combine(_workspace.GameDirectory, "BepInEx", "core", "BepInEx.Core.dll"));

        Assert.Equal(["BepInEx/core/BepInEx.Core.dll"], (await DetectAsync())?.Files);
    }

    [Fact]
    public async Task ChangedFileIsNotCalledMissing()
    {
        await InstallAsync();
        File.WriteAllText(Path.Combine(_workspace.GameDirectory, "winhttp.dll"), "malware");

        var report = await _inspector.InspectAsync(TestComponents.Config(_workspace.GameDirectory));

        Assert.Null(report.Quarantine);
        Assert.False(report.IsReady);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{"directory":null,"files":null}""")]
    [InlineData("""{"damagedGameFiles":"many"}""")]
    public void DamagedReceiptIsIgnored(string content)
    {
        _workspace.Write("game/" + InstallReceipt.FileName, content);

        Assert.False(InstallReceipt.Read(_workspace.GameDirectory)?.Claims(_workspace.GameDirectory) ?? false);
        Assert.Empty(InstallReceipt.Read(_workspace.GameDirectory)?.Files ?? []);
        Assert.Null(InstallReceipt.Read(_workspace.GameDirectory)?.GameFileProblem);
    }

    [Fact]
    public void GameFileChecksAreRecordedNextToEverythingElse()
    {
        var folder = Path.Combine(_workspace.Root, "new-game");
        InstallReceipt.ClaimNewFolder(folder);
        InstallReceipt.RecordFiles(folder, ["winhttp.dll"]);

        Assert.Equal("2 game files are missing or damaged.", InstallReceipt.RecordGameFileCheck(folder, new GameFileReport(9, ["a"], ["b"])));
        Assert.Equal("The game files could not be checked.", InstallReceipt.RecordGameFileCheck(folder, null));
        Assert.Equal("1 game file is missing or damaged.", InstallReceipt.RecordGameFileCheck(folder, new GameFileReport(9, [], ["b"])));

        InstallReceipt.RecordFiles(folder, ["winhttp.dll", "version.dll"]);
        var receipt = InstallReceipt.Read(folder)!;
        Assert.Equal("1 game file is missing or damaged.", receipt.GameFileProblem);
        Assert.Equal(["version.dll", "winhttp.dll"], receipt.Files);
        Assert.True(receipt.Claims(folder));

        Assert.Null(InstallReceipt.RecordGameFileCheck(folder, new GameFileReport(9, [], [])));
        Assert.Null(InstallReceipt.Read(folder)!.GameFileProblem);
        Assert.True(InstallReceipt.Read(folder)!.Claims(folder));
    }

    public void Dispose() => _workspace.Dispose();

    private Task<QuarantineReport?> DetectAsync() => _detector.DetectAsync(_workspace.GameDirectory);

    private async Task InstallAsync()
    {
        var log = new RecordingLog();
        var pipeline = new InstallPipeline(
            _manifest,
            _store,
            new ComponentInspector(_store),
            _inspector,
            new DepotDownloaderRunner(_manifest.Game, _workspace.Paths, log),
            new InstallPreflight(_manifest.Game, _workspace.Paths, new StubStorage()),
            _detector,
            _workspace.Paths,
            log);
        var result = await pipeline.RunAsync(TestComponents.Config(_workspace.GameDirectory), false, new StubSteam("player_one", "unused"));
        Assert.True(result.Succeeded, result.Message);
    }
}
