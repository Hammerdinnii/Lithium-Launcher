using Avalonia.Controls;
using Avalonia.VisualTree;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Updates;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("App")]
public sealed class AppUpdateTests(HeadlessApp app)
{
    private const string Config = """{"readyForPlay":false,"latestLauncherVersion":"1.3.0"}""";

    private const string OldProgram = "launcher 1.2.0";

    [Fact]
    public Task UpdateNowInstallsAndCloses() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();
        var release = new TestRelease(harness.Http).Publish();
        var settings = await File.ReadAllBytesAsync(harness.Workspace.Paths.ConfigFile);
        var updater = harness.Main.Play.Notices.Updater;
        var texts = new List<string?>();
        updater.PropertyChanged += (_, arguments) =>
        {
            if (arguments.PropertyName == nameof(SelfUpdateViewModel.StatusText) && texts.LastOrDefault() != updater.StatusText)
            {
                texts.Add(updater.StatusText);
            }
        };
        Assert.Equal(["Update Now", "Dismiss", "Manual Download / Release Notes"], Buttons(harness));

        using var signal = AnswerHandoff(harness);
        await updater.StartCommand.ExecuteAsync(null);

        Assert.True(harness.Shell.IsClosed);
        Assert.Equal("Checking release…", texts[0]);
        Assert.Contains("Downloading (100% / 0.3 of 0.3 MB)…", texts);
        Assert.Equal(["Verifying SHA-256…", "Restarting to finish update…"], texts.TakeLast(2));
        Assert.False(harness.Main.Play.PrimaryCommand.CanExecute(null));
        var staged = Assert.Single(Directory.GetFiles(harness.Workspace.Paths.Updates));
        Assert.Equal(release.Program, await File.ReadAllBytesAsync(staged));
        Assert.Equal(settings, await File.ReadAllBytesAsync(harness.Workspace.Paths.ConfigFile));
    });

    [Fact]
    public Task PlayAndRepairAreLockedDuringTheDownload() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync(gameInstalled: true);
        var release = new TestRelease(harness.Http).Publish();
        harness.Http.Hang(release.StorageUrl);
        await harness.InstallAsync();
        var (play, setup, updater) = (harness.Main.Play, harness.Main.Setup, harness.Main.Play.Notices.Updater);
        Assert.True(play.PrimaryCommand.CanExecute(null));

        var update = updater.StartCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Http.Requests.Contains(release.StorageUrl));

        Assert.False(play.PrimaryCommand.CanExecute(null));
        Assert.False(play.RepairGameCommand.CanExecute(null));
        Assert.False(setup.StartCommand.CanExecute(null));
        Assert.False(setup.RepairCommand.CanExecute(null));
        Assert.False(setup.ResetCommand.CanExecute(null));
        Assert.Contains(PlayViewModel.UpdatingHint, harness.VisibleText, StringComparison.Ordinal);
        Assert.Equal(["Cancel"], Buttons(harness));
        harness.Capture("update-checking");

        updater.CancelCommand.Execute(null);
        await update;

        Assert.False(updater.IsBusy);
        Assert.Null(updater.Failure);
        Assert.True(play.PrimaryCommand.CanExecute(null));
        Assert.True(setup.RepairCommand.CanExecute(null));
        Assert.Empty(Directory.GetFiles(harness.Workspace.Paths.Updates));
        Assert.False(harness.Shell.IsClosed);
        AssertUnchanged(harness);
    });

    [Fact]
    public Task DownloadShowsPercentAndMegabytes() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();
        var updater = harness.Main.Play.Notices.Updater;
        var release = new TestRelease(harness.Http).Publish();
        harness.Http.Hang(release.StorageUrl);
        var update = updater.StartCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Http.Requests.Contains(release.StorageUrl));

        updater.Progress = new UpdateProgress(UpdateStage.Downloading, new(42_467_328, 101_019_978));

        Assert.Contains("Downloading (42% / 40.5 of 96.3 MB)…", harness.VisibleText, StringComparison.Ordinal);
        Assert.False(updater.IsIndeterminate);
        harness.Capture("update-downloading");
        updater.Progress = new UpdateProgress(UpdateStage.Downloading, new(42_467_328, 0));
        Assert.Equal("Downloading (40.5 MB)…", updater.StatusText);
        Assert.True(updater.IsIndeterminate);
        updater.Progress = new UpdateProgress(UpdateStage.Restarting);
        Assert.False(updater.CancelCommand.CanExecute(null));
        updater.Progress = new UpdateProgress(UpdateStage.Verifying);
        updater.CancelCommand.Execute(null);
        await update;
    });

    [Fact]
    public Task WrongChecksumOffersTheReleasePage() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();
        var release = new TestRelease(harness.Http);
        release.Publish(served: TestPrograms.Create("something else", padding: 200_000));
        var notices = harness.Main.Play.Notices;

        await notices.Updater.StartCommand.ExecuteAsync(null);

        Assert.Contains(LauncherSelfUpdater.WrongChecksum, harness.VisibleText, StringComparison.Ordinal);
        Assert.Equal(["Try Again", "Dismiss", "Open Release Page"], Buttons(harness));
        harness.Capture("update-failed");
        notices.DownloadUpdateCommand.Execute(null);
        Assert.Equal("https://github.com/Hammerdinnii/Lithium-Launcher/releases/latest", harness.Shell.Opened?.ToString());
        Assert.Empty(harness.UpdateProcesses.Started);
        AssertUnchanged(harness);

        release.Publish();
        using var signal = AnswerHandoff(harness);
        await notices.Updater.StartCommand.ExecuteAsync(null);
        Assert.True(harness.Shell.IsClosed);
    });

    [Fact]
    public Task RunningGameAsksToCloseIt() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();
        new TestRelease(harness.Http).Publish();
        harness.IsGameRunning = true;
        var updater = harness.Main.Play.Notices.Updater;

        await updater.StartCommand.ExecuteAsync(null);

        Assert.Contains(LauncherSelfUpdater.GameRunning, harness.VisibleText, StringComparison.Ordinal);
        Assert.False(harness.Shell.IsClosed);
        harness.Capture("update-game-running");
        harness.IsGameRunning = false;
        using var signal = AnswerHandoff(harness);
        await updater.StartCommand.ExecuteAsync(null);
        Assert.True(harness.Shell.IsClosed);
    });

    [Fact]
    public Task ReadOnlyFolderIsExplained() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();
        harness.Storage.WriteError = new UnauthorizedAccessException();

        await harness.Main.Play.Notices.Updater.StartCommand.ExecuteAsync(null);

        Assert.Contains(LauncherSelfUpdater.ReadOnlyFolder, harness.VisibleText, StringComparison.Ordinal);
    });

    [Fact]
    public Task OfflineIsExplained() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();

        await harness.Main.Play.Notices.Updater.StartCommand.ExecuteAsync(null);

        Assert.Contains("Check your connection", harness.VisibleText, StringComparison.Ordinal);
        AssertUnchanged(harness);
    });

    [Fact]
    public Task RunningInstallIsNotInterrupted() => app.RunAsync(async () =>
    {
        using var harness = await StartAsync();
        harness.Main.Setup.IsBusy = true;

        await harness.Main.Play.Notices.Updater.StartCommand.ExecuteAsync(null);

        Assert.Contains("being installed or repaired", harness.Main.Play.Notices.Updater.Failure, StringComparison.Ordinal);
        harness.Main.Setup.IsBusy = false;
    });

    [Theory]
    [InlineData(UpdateFailure.NotReplaced, "could not replace the launcher")]
    [InlineData(UpdateFailure.DidNotStart, "did not start")]
    [InlineData(UpdateFailure.StillRunning, "did not close in time")]
    public Task RollbackIsExplainedAfterTheRestart(UpdateFailure failure, string expected) => app.RunAsync(async () =>
    {
        using var harness = await StartAsync(startedWith: new UpdateArguments { Failure = failure });

        Assert.Contains(expected, harness.VisibleText, StringComparison.Ordinal);
        Assert.Equal(["Try Again", "Dismiss", "Open Release Page"], Buttons(harness));
        harness.Main.Play.Notices.DismissUpdateCommand.Execute(null);
        Assert.False(harness.Main.Play.Notices.ShowUpdate);
    });

    [Fact]
    public Task RollbackIsExplainedWithoutAServer() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(online: false, publicRelease: true, startedWith: new UpdateArguments { Failure = UpdateFailure.NotReplaced });
        await harness.StartAsync();

        Assert.Contains("could not replace the launcher", harness.VisibleText, StringComparison.Ordinal);
        Assert.Equal(["Dismiss", "Open Release Page"], Buttons(harness));
    });

    [Fact]
    public Task RequiredUpdateCanBeInstalledButNotDismissed() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(publicRelease: true, version: "1.2.0", remoteConfig: """{"readyForPlay":false,"minLauncherVersion":"1.3.0"}""");
        await harness.StartAsync();

        Assert.Equal(["Update Now", "Manual Download / Release Notes"], Buttons(harness));
        harness.Capture("update-required");
    });

    [Fact]
    public Task PrivateBuildHasNoUpdateButton() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(version: "1.2.0", remoteConfig: Config);
        await harness.StartAsync();

        Assert.Equal(["Dismiss"], Buttons(harness));
        Assert.False(harness.Main.Play.Notices.Updater.StartCommand.CanExecute(null));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task OnlyTheBuiltInServerCanNameTheDownload(bool isCustomServer) => app.RunAsync(async () =>
    {
        const string address = "https://play.lithium.test/files/launcher.exe";
        var program = TestPrograms.Create("from the server");
        using var harness = new AppHarness(
            configured: isCustomServer,
            publicRelease: true,
            version: "1.2.0",
            defaults: new ServerDefaults(isCustomServer ? "https://official.lithium.test" : "https://play.lithium.test", new PhotonSettings()),
            remoteConfig: $$"""{"readyForPlay":false,"latestLauncherVersion":"1.3.0","launcherDownloadUrl":"{{address}}","launcherSha256":"{{TestArchives.Sha256(program)}}"}""");
        TestPrograms.Write(harness.LauncherPath, OldProgram);
        var release = new TestRelease(harness.Http).Publish();
        harness.Http.Bytes(address, program);
        await harness.StartAsync();

        using var signal = AnswerHandoff(harness);
        await harness.Main.Play.Notices.Updater.StartCommand.ExecuteAsync(null);

        Assert.True(harness.Shell.IsClosed);
        Assert.Equal(isCustomServer, harness.Http.Requests.Contains(release.ApiUrl));
        Assert.Equal(!isCustomServer, harness.Http.Requests.Contains(address));
    });

    [Fact]
    public Task FirstStartAfterAnUpdateCleansUp() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(publicRelease: true, version: "1.3.0", remoteConfig: Config);
        TestPrograms.Write(harness.LauncherPath, "launcher 1.3.0");
        TestPrograms.Write($"{harness.LauncherPath}.old", OldProgram);

        await harness.StartAsync();
        await harness.Services.UpdateCleanup;

        Assert.False(File.Exists($"{harness.LauncherPath}.old"));
        Assert.False(harness.Main.Play.Notices.ShowUpdate);
    });

    private static async Task<AppHarness> StartAsync(bool gameInstalled = false, UpdateArguments? startedWith = null)
    {
        var harness = new AppHarness(publicRelease: true, version: "1.2.0", remoteConfig: Config, gameInstalled: gameInstalled, startedWith: startedWith);
        TestPrograms.Write(harness.LauncherPath, OldProgram);
        await harness.StartAsync();
        return harness;
    }

    private static IDisposable AnswerHandoff(AppHarness harness)
    {
        var answer = new HandoffAnswer();
        harness.UpdateProcesses.OnStart = (_, _) => answer.Signal = UpdateSignal.Raise(Environment.ProcessId);
        return answer;
    }

    private static string[] Buttons(AppHarness harness)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return harness.Window.GetVisualDescendants()
            .OfType<Button>()
            .Where(button => button.Content is "Update Now" or "Try Again" or "Cancel" or "Dismiss" or "Open Release Page" or "Manual Download / Release Notes")
            .Where(button => button.IsEffectivelyVisible)
            .OrderBy(button => button.Content is "Open Release Page" or "Manual Download / Release Notes")
            .Select(button => (string)button.Content!)
            .ToArray();
    }

    private static void AssertUnchanged(AppHarness harness) =>
        Assert.Equal(TestPrograms.Create(OldProgram), File.ReadAllBytes(harness.LauncherPath));

    private sealed class HandoffAnswer : IDisposable
    {
        public UpdateSignal? Signal { get; set; }

        public void Dispose() => Signal?.Dispose();
    }
}
