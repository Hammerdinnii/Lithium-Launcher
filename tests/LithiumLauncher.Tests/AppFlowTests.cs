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
}
