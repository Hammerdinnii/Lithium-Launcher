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
}
