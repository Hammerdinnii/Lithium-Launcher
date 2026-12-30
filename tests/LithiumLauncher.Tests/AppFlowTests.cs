using System.ComponentModel;
using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.VisualTree;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.App.Views;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("App")]
public sealed class AppFlowTests(HeadlessApp app)
{
    [Fact]
    public Task SteamFailureIsCalmAndKeepsTheLogBehindAToggle() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Install);
        var prompt = harness.Main.SteamPrompt;

        var running = harness.Main.Play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => prompt.IsAskingCredentials);
        prompt.Username = "player_one";
        prompt.Password = "wrong-password-1";
        prompt.SubmitCredentialsCommand.Execute(null);
        await running;

        Assert.True(harness.Main.Play.HasProblem);
        Assert.Equal(SteamProblem.For(SteamProblemKind.WrongPassword).Message, harness.Main.Play.Hint);
        Assert.Contains("Show technical details", harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidPassword", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-steam-problem");

        var details = harness.Window.GetVisualDescendants().OfType<TechnicalDetailsView>().Single(view => view.IsEffectivelyVisible);
        details.GetVisualDescendants().OfType<Expander>().Single().IsExpanded = true;

        Assert.Contains("[line withheld]", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("InitializeSteam failed", harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("player_one", harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("wrong-password-1", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-steam-problem-details");
    });

    [Fact]
    public Task FullDiskIsExplainedOnThePlayPage() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        harness.Storage.FreeBytes = 2 * InstallPreflight.Gigabyte;
        await harness.StartAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Install);

        await harness.Main.Play.PrimaryCommand.ExecuteAsync(null);

        Assert.False(harness.Main.SteamPrompt.IsOpen);
        Assert.Contains("not enough free space", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-disk-full");
    });

    [Fact]
    public Task RemovedFilesAreRepairedWithOneClick() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.StartAsync();
        await harness.Main.Setup.StartCommand.ExecuteAsync(null);
        Assert.True(harness.Main.Play.IsReady);
        File.Delete(Path.Combine(harness.Workspace.GameDirectory, "winhttp.dll"));

        await harness.Main.Setup.InspectAsync();

        Assert.Equal("Repair Missing Files", harness.Main.Play.PrimaryLabel);
        Assert.Contains("gone now", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-quarantine");
        harness.Open(harness.Main.Setup);
        Assert.Contains("winhttp.dll was installed but is gone now.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("details-quarantine");

        await harness.Main.Play.PrimaryCommand.ExecuteAsync(null);

        Assert.True(harness.Main.Play.IsReady);
        Assert.False(harness.Main.Setup.HasMissingFiles);
        Assert.False(harness.Main.Play.HasProblem);
    });

    [Theory]
    [InlineData(null, "cancelled")]
    [InlineData("wrong-password-1", "password")]
    public Task UnfinishedRepairIsNeverCalledVerified(string? password, string reason) => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        var (play, setup) = (harness.Main.Play, harness.Main.Setup);
        var file = Path.Combine(harness.Workspace.GameDirectory, "SyntheticGame_Data", "level0");
        var original = File.ReadAllBytes(file);
        File.WriteAllText(file, "damaged");

        var repair = setup.RepairCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => setup.SteamPrompt.IsAskingCredentials);
        Assert.Contains("1 game file is missing or damaged", setup.SteamPrompt.Reason, StringComparison.Ordinal);
        if (password is null)
        {
            setup.SteamPrompt.Close();
        }
        else
        {
            setup.SteamPrompt.Username = "player_one";
            setup.SteamPrompt.Password = password;
            setup.SteamPrompt.SubmitCredentialsCommand.Execute(null);
        }

        await repair;

        Assert.Contains(reason, play.Hint, StringComparison.OrdinalIgnoreCase);
        Assert.True(play.IsReady);
        harness.Capture("play-unfinished-repair");
        harness.Open(setup);
        await setup.InspectAsync();
        foreach (var text in new[] { setup.Summary, play.Hint })
        {
            Assert.Contains("1 game file is missing or damaged", text, StringComparison.Ordinal);
        }

        Assert.True(setup.HasProblem);
        Assert.True(play.HasProblem);
        Assert.True(setup.Steps[0].NeedsAttention);
        Assert.DoesNotContain("verified. ", harness.VisibleText, StringComparison.OrdinalIgnoreCase);
        harness.Capture("details-unfinished-repair");

        File.WriteAllBytes(file, original);
        await setup.StartCommand.ExecuteAsync(null);

        Assert.Equal("Everything is installed and verified.", setup.Summary);
        Assert.Equal("Files verified. Ready to go.", play.Hint);
    });

    [Fact]
    public Task KnownDamageIsRememberedUntilACheckFinishes() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        var (play, setup) = (harness.Main.Play, harness.Main.Setup);
        var file = Path.Combine(harness.Workspace.GameDirectory, "SyntheticGame_Data", "level0");
        var original = File.ReadAllBytes(file);
        File.WriteAllText(file, "damaged");
        var repair = setup.RepairCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => setup.SteamPrompt.IsAskingCredentials);
        setup.SteamPrompt.Close();
        await repair;

        repair = setup.RepairCommand.ExecuteAsync(null);
        setup.CancelCommand.Execute(null);
        await repair;

        Assert.True(setup.WasCancelled);
        AssertDamageIsShown(play, setup);

        var restarted = new MainWindowViewModel(harness.Services, harness.Shell);
        await restarted.Setup.InspectAsync();

        AssertDamageIsShown(restarted.Play, restarted.Setup);

        File.WriteAllBytes(file, original);
        await restarted.Setup.StartCommand.ExecuteAsync(null);
        await setup.InspectAsync();

        foreach (var finished in new[] { restarted.Setup, setup })
        {
            Assert.Null(finished.GameFileProblem);
            Assert.Equal(SetupState.Completed, finished.Steps[0].State);
        }

        Assert.Equal("Everything is installed and verified.", restarted.Setup.Summary);
        Assert.Equal("Files verified. Ready to go.", restarted.Play.Hint);
    });

    [Fact]
    public Task FastCrashShowsARecoveryBannerThatRepairs() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        var play = harness.Main.Play;

        var playing = play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => play.Stage == PlayStage.Playing);
        Assert.False(play.RepairGameCommand.CanExecute(null));
        harness.Games.Current!.Exit(unchecked((int)0xC0000005));
        await playing;

        Assert.True(play.IsReady);
        Assert.Contains("Rec Room closed right after it started", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("0xC0000005", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-crash-banner");

        await play.RepairGameCommand.ExecuteAsync(null);

        Assert.False(play.HasGameProblem);
        Assert.True(play.IsReady);
    });

    [Fact]
    public Task FirstLaunchNoteStaysUntilTheModFilesAreFinished() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        var play = harness.Main.Play;
        Assert.DoesNotContain(PlayViewModel.FirstLaunchNote, harness.VisibleText, StringComparison.Ordinal);

        var playing = play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => play.Stage == PlayStage.Playing);

        Assert.Contains(PlayViewModel.FirstLaunchNote, harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Rec Room is starting for the first time.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-first-launch");

        harness.Workspace.Write("game/BepInEx/interop/assembly-hash.txt", "0123456789abcdef0123456789abcdef");
        await AppHarness.WaitForAsync(() => !play.ShowFirstLaunchNote);

        Assert.DoesNotContain(PlayViewModel.FirstLaunchNote, harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Rec Room is running. Keep the black window open while you play.", harness.VisibleText, StringComparison.Ordinal);
        harness.Games.Current!.Exit(0);
        await playing;
        Assert.Equal("Files verified. Ready to go.", play.Hint);

        playing = play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => play.Stage == PlayStage.Playing);

        Assert.False(play.ShowFirstLaunchNote);
        Assert.Equal("Rec Room is running.", play.Hint);
        harness.Games.Current!.Exit(0);
        await playing;

        Directory.Delete(Path.Combine(harness.Workspace.GameDirectory, "BepInEx", "interop"), recursive: true);
        playing = play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => play.Stage == PlayStage.Playing);

        Assert.Contains(PlayViewModel.FirstLaunchNote, harness.VisibleText, StringComparison.Ordinal);
        harness.Games.Current!.Exit(0);
        await playing;
    });

    [Fact]
    public Task MissingConnectorIsShownWhileTheGameRunsAndCanBeDismissed() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        var play = harness.Main.Play;
        var playing = play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => play.Stage == PlayStage.Playing);

        harness.Workspace.Write("game/BepInEx/LogOutput.log", "[Message:   BepInEx] Chainloader startup complete\n");
        await AppHarness.WaitForAsync(() => play.HasGameProblem);

        Assert.Contains("Close Rec Room, then click Repair Game Files.", harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain(PlayViewModel.FirstLaunchNote, harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-connector-missing");
        play.DismissGameProblemCommand.Execute(null);
        harness.Games.Current!.Exit(0);
        await playing;

        Assert.False(play.HasGameProblem);
    });

    [Fact]
    public Task BannerExportsACleanSupportBundle() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true, remoteConfig: AppHarness.ReadyConfig);
        harness.Registry.Set(@"HKEY_CURRENT_USER\Software\Valve\Steam", "AutoLoginUser", "quill_plays");
        await harness.InstallAsync();
        var play = harness.Main.Play;
        var playing = play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => play.Stage == PlayStage.Playing);
        harness.Workspace.Write("game/BepInEx/LogOutput.log", $"hello quill_plays at https://play.lithium.test with {TestComponents.PhotonVoice}\n");
        harness.Games.Current!.Exit(3);
        await playing;

        await play.Support.ExportCommand.ExecuteAsync(null);

        Assert.Contains("to your desktop", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-crash-exported");
        var file = Assert.Single(Directory.GetFiles(harness.DesktopDirectory, "*.zip"));
        Assert.Equal(file, harness.Shell.Revealed);
        using var archive = ZipFile.OpenRead(file);
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            var text = await reader.ReadToEndAsync();
            Assert.DoesNotContain("quill_plays", text, StringComparison.Ordinal);
            Assert.DoesNotContain("play.lithium.test", text, StringComparison.Ordinal);
            Assert.DoesNotContain(TestComponents.PhotonVoice, text, StringComparison.Ordinal);
        }
    });

    [Fact]
    public Task RepairPageChecksTheFilesAgainWhenItOpens() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        Assert.False(harness.Main.Setup.HasMissingFiles);
        File.Delete(Path.Combine(harness.Workspace.GameDirectory, "winhttp.dll"));

        harness.Open(harness.Main.Setup);

        await AppHarness.WaitForAsync(() => harness.Main.Setup.HasMissingFiles);
    });

    [Theory]
    [InlineData(225, "antivirus")]
    [InlineData(193, "Repair the game files")]
    public Task RefusedStartIsExplained(int error, string expected) => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        harness.Games.Refusal = new Win32Exception(error);

        await harness.Main.Play.PrimaryCommand.ExecuteAsync(null);

        Assert.True(harness.Main.Play.HasProblem);
        Assert.Contains(expected, harness.Main.Play.Hint, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public Task VrHintWarnsButNeverBlocks() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        var play = harness.Main.Play;
        Assert.False(play.ShowVrHint);

        play.IsVrMode = true;
        await AppHarness.WaitForAsync(() => play.ShowVrHint);
        await AppHarness.WaitForAsync(() => play.IsReady);

        Assert.True(play.PrimaryCommand.CanExecute(null));
        Assert.Contains("No VR software was found", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-vr-hint");

        play.SwitchToScreenCommand.Execute(null);
        await AppHarness.WaitForAsync(() => !play.ShowVrHint);
        Assert.True(play.IsScreenMode);
        Assert.DoesNotContain("No VR software was found", harness.VisibleText, StringComparison.Ordinal);
    });

    [Fact]
    public Task VrHintGoesAwayOnceVrSoftwareIsInstalled() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        harness.Main.Play.IsVrMode = true;
        await AppHarness.WaitForAsync(() => harness.Main.Play.ShowVrHint);

        harness.Workspace.Write("programs/Oculus/Support/oculus-runtime/OVRServer_x64.exe", "x");
        await harness.Main.Play.RefreshStatusAsync();

        Assert.True(harness.Main.Play.ShowVrHint);
        Assert.Contains("SteamVR was not found", harness.VisibleText, StringComparison.Ordinal);

        harness.Workspace.Write("programs-x86/Steam/steamapps/common/SteamVR/bin/win64/vrserver.exe", "x");
        await harness.Main.Play.RefreshStatusAsync();

        Assert.False(harness.Main.Play.ShowVrHint);
        Assert.True(harness.Main.Play.IsVrMode);
    });

    [Fact]
    public Task AnnouncementStaysAwayAfterDismissing() => app.RunAsync(async () =>
    {
        const string Config = "{\"readyForPlay\":false,\"announcement\":\"Double XP this weekend. Join us on Saturday at 20:00.\"}";
        using var harness = AppHarness.ForPlayer(Config);
        await harness.StartAsync();
        var notices = harness.Main.Play.Notices;

        Assert.Contains("Double XP this weekend.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-announcement");
        notices.DismissAnnouncementCommand.Execute(null);
        Assert.DoesNotContain("Double XP", harness.VisibleText, StringComparison.Ordinal);

        await harness.Main.Play.RefreshStatusAsync();
        Assert.False(notices.HasAnnouncement);

        harness.SetRemoteConfig("{\"readyForPlay\":false,\"announcement\":\"A new quest is out.\"}");
        await harness.Main.Play.RefreshStatusAsync();
        Assert.Contains("A new quest is out.", harness.VisibleText, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task UpdateNoticeLinksToGitHubOnlyInPublicReleases(bool publicRelease) => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(publicRelease: publicRelease, remoteConfig: "{\"readyForPlay\":false,\"latestLauncherVersion\":\"0.2.0\"}");
        await harness.StartAsync();
        var notices = harness.Main.Play.Notices;

        Assert.Contains("Version 0.2.0 of the launcher is ready. You have 0.1.0.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture(publicRelease ? "play-update-public" : "play-update-private");
        notices.DownloadUpdateCommand.Execute(null);

        Assert.Equal(publicRelease ? "https://github.com/Hammerdinnii/Lithium-Launcher/releases/latest" : null, harness.Shell.Opened?.ToString());
        Assert.Equal(!publicRelease, harness.VisibleText.Contains("Ask the person who gave you this launcher", StringComparison.Ordinal));
        notices.DismissUpdateCommand.Execute(null);
        Assert.False(notices.HasUpdate);
    });

    [Fact]
    public Task RequiredUpdateCannotBeDismissed() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(remoteConfig: "{\"readyForPlay\":false,\"minLauncherVersion\":\"0.2.0\"}");
        await harness.StartAsync();
        var notices = harness.Main.Play.Notices;

        notices.DismissUpdateCommand.Execute(null);

        Assert.True(notices.HasUpdate);
        Assert.False(notices.CanDismissUpdate);
        Assert.Contains("too old for the LithiumRR server", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-update-required");
    });

    [Fact]
    public Task DesktopShortcutPointsAtTheLauncher() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        harness.Open(harness.Main.Settings);

        harness.Main.Settings.CreateShortcutCommand.Execute(null);

        Assert.Equal(Path.Combine(harness.DesktopDirectory, "LithiumRR Launcher.lnk"), harness.Shortcuts.Path);
        Assert.EndsWith("LithiumRR-Launcher.exe", harness.Shortcuts.Target, StringComparison.Ordinal);
        Assert.Contains("The shortcut is on your desktop.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("settings-shortcut");

        harness.Shortcuts.Refusal = new UnauthorizedAccessException();
        harness.Main.Settings.CreateShortcutCommand.Execute(null);
        Assert.True(harness.Main.Settings.ShortcutFailed);
    });

    [Fact]
    public Task CleanReinstallAsksFirstAndThenStartsOver() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig, gameInstalled: true);
        await harness.InstallAsync();
        var setup = harness.Main.Setup;
        var folder = harness.Workspace.Paths.DefaultInstallDirectory;
        harness.Open(setup);
        harness.Capture("details-start-over");

        setup.ResetCommand.Execute(null);
        Assert.Contains("Delete the game folder and start over?", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("reset-confirm");
        setup.CancelResetCommand.Execute(null);
        await setup.ConfirmResetCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(folder, "winhttp.dll")));

        setup.ResetCommand.Execute(null);
        var running = setup.ConfirmResetCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Main.SteamPrompt.IsAskingCredentials);
        Assert.Empty(Directory.GetFileSystemEntries(folder));
        harness.Main.SteamPrompt.DismissCommand.Execute(null);
        await running;

        Assert.Equal(PlayStage.Install, harness.Main.Play.Stage);
        Assert.Equal("Install LithiumRR", harness.Main.Play.PrimaryLabel);
    });

    [Fact]
    public Task CleanReinstallRefusesAFolderTheLauncherDidNotCreate() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.InstallAsync();
        harness.Open(harness.Main.Setup);

        harness.Main.Setup.ResetCommand.Execute(null);

        Assert.False(harness.Main.Setup.IsConfirmingReset);
        Assert.Contains(GameFolderReset.NotOurs, harness.VisibleText, StringComparison.Ordinal);
        await harness.Main.Setup.ConfirmResetCommand.ExecuteAsync(null);
        Assert.True(harness.Main.Play.IsReady);
        Assert.True(File.Exists(Path.Combine(harness.Workspace.GameDirectory, "winhttp.dll")));
    });

    private static void AssertDamageIsShown(PlayViewModel play, SetupViewModel setup)
    {
        foreach (var text in new[] { setup.Summary, play.Hint })
        {
            Assert.Contains("1 game file is missing or damaged", text, StringComparison.Ordinal);
        }

        Assert.True(setup.HasProblem);
        Assert.True(play.HasProblem);
        Assert.True(play.IsReady);
        Assert.True(setup.Steps[0].NeedsAttention);
    }
}
