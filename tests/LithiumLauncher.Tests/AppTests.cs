using Avalonia.Controls;
using Avalonia.VisualTree;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("App")]
public sealed class AppTests(HeadlessApp app)
{
    [Fact]
    public Task FirstRunExplainsWhatIsMissing() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(configured: false);
        await harness.StartAsync();

        Assert.Equal("No server set", harness.Main.Play.StatusLabel);
        Assert.Equal("Set up", harness.Main.Play.PlayLabel);
        harness.Capture("play-first-run");

        harness.Main.Play.PlayCommand.Execute(null);

        Assert.Same(harness.Main.Setup, harness.Main.SelectedPage.Content);
        harness.Capture("setup-first-run");
    });

    [Fact]
    public Task SetupRunsFromTheWindowAndUnlocksPlay() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(gameInstalled: true);
        await harness.StartAsync();
        Assert.False(harness.Main.Play.IsReady);

        await harness.Main.Setup.StartCommand.ExecuteAsync(null);

        Assert.Null(harness.Main.Setup.Failure);
        Assert.All(harness.Main.Setup.Steps, step => Assert.True(step.IsCompleted, step.Message));
        Assert.True(harness.Main.Play.IsReady);
        Assert.Equal("Play", harness.Main.Play.PlayLabel);
        Assert.Equal("Online", harness.Main.Play.StatusLabel);
        Assert.Equal("128", harness.Main.Play.PlayersText);
        Assert.Equal("Golden Trophy", harness.Main.Play.ChallengeTitle);
        harness.Capture("play-ready");
        harness.Main.SelectedPage = harness.Main.Pages[1];
        harness.Capture("setup-done");
        harness.Main.SelectedPage = harness.Main.Pages[3];
        await AppHarness.WaitForAsync(() => harness.Main.Trust.Components.Count == 4 && harness.Main.Trust.LauncherSha256.Length == 64);
        Assert.Equal(["Verified", "Verified", "Verified", "Checked on use"], harness.Main.Trust.Components.Select(item => item.StateLabel));
        harness.Capture("trust");
    });

    [Fact]
    public Task SteamSignInIsRequestedAndForgotten() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        harness.Main.SelectedPage = harness.Main.Pages[1];
        var prompt = harness.Main.SteamPrompt;

        var running = harness.Main.Setup.StartCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => prompt.IsAskingCredentials);
        prompt.Username = "not valid";
        prompt.SubmitCredentialsCommand.Execute(null);
        Assert.NotNull(prompt.Error);
        harness.Capture("steam-sign-in");

        prompt.Username = "guard_app";
        prompt.Password = "correct-horse-battery";
        prompt.SubmitCredentialsCommand.Execute(null);
        Assert.Equal("", prompt.Password);
        Assert.Equal("", prompt.Username);

        await AppHarness.WaitForAsync(() => prompt.IsAskingCode);
        harness.Capture("steam-guard");
        prompt.GuardCode = "R2D2C";
        prompt.SubmitCodeCommand.Execute(null);
        Assert.Equal("", prompt.GuardCode);
        await running;

        Assert.Null(harness.Main.Setup.Failure);
        Assert.False(prompt.IsOpen);
        Assert.True(harness.Main.Play.IsReady);
    });

    [Fact]
    public Task CancellingSetupClosesTheSteamPrompt() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();

        var running = harness.Main.Setup.StartCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Main.SteamPrompt.IsAskingCredentials);
        harness.Main.Setup.CancelCommand.Execute(null);
        await running;

        Assert.False(harness.Main.SteamPrompt.IsOpen);
        Assert.False(harness.Main.Setup.IsBusy);
        Assert.Contains("cancelled", harness.Main.Setup.Failure, StringComparison.Ordinal);
    });

    [Fact]
    public Task SettingsAreValidatedAndSaved() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        harness.Main.SelectedPage = harness.Main.Pages[2];
        var settings = harness.Main.Settings;

        settings.ServerUrl = "http://insecure.test";
        settings.SaveCommand.Execute(null);
        Assert.NotNull(settings.Error);
        Assert.Equal("https://play.lithium.test", harness.Services.Config.ServerUrl);
        harness.Capture("settings-error");

        settings.ServerUrl = "Other.lithium.test";
        settings.SaveCommand.Execute(null);
        Assert.Null(settings.Error);
        Assert.Equal("https://other.lithium.test", harness.Services.Config.ServerUrl);
    });

    [Fact]
    public Task EveryPageHasAVisibleIcon() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        harness.Capture("navigation");

        var icons = harness.Window.GetVisualDescendants()
            .OfType<Avalonia.Controls.Shapes.Path>()
            .Where(path => path.Classes.Contains("icon"))
            .ToArray();

        Assert.Equal(harness.Main.Pages.Count, icons.Length);
        Assert.All(icons, icon =>
        {
            Assert.NotNull(icon.Data);
            Assert.NotNull(icon.Stroke);
        });
    });

    [Fact]
    public Task ModeToggleIsRemembered() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();

        harness.Main.Play.IsVrMode = true;

        Assert.Equal(LaunchMode.VR, harness.Services.Config.LaunchMode);
        Assert.False(harness.Main.Play.IsScreenMode);
    });

    [Fact]
    public void OrdinaryBuildsAreNotMarkedAsPublicReleases() => Assert.False(BuildInfo.IsPublicRelease);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TrustPageOnlyPointsToGitHubInPublicReleases(bool publicRelease) => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(publicRelease: publicRelease);
        await harness.StartAsync();
        harness.Main.SelectedPage = harness.Main.Pages[3];
        await AppHarness.WaitForAsync(() => harness.Main.Trust.LauncherSha256.Length == 64);
        harness.Capture(publicRelease ? "trust-public" : "trust-private");

        var text = string.Join('\n', harness.Window.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible)
            .Select(block => block.Text));

        Assert.Equal(!publicRelease, text.Contains("This is a private test build", StringComparison.Ordinal));
        Assert.Equal(publicRelease, text.Contains("GitHub", StringComparison.Ordinal));
        Assert.Equal(publicRelease, text.Contains("gh attestation verify", StringComparison.Ordinal));
        Assert.Equal(publicRelease, text.Contains(BuildInfo.RepositorySlug, StringComparison.Ordinal));
        Assert.Contains(harness.Main.Trust.LauncherSha256, text, StringComparison.Ordinal);
    });

    [Fact]
    public Task AttestationCommandIsCopied() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(publicRelease: true);
        await harness.StartAsync();

        await harness.Main.Trust.CopyCommandCommand.ExecuteAsync(null);

        Assert.Equal("gh attestation verify LithiumRR-Launcher-win-x64.exe --repo Hammerdinnii/Lithium-Launcher", harness.Shell.Copied);
    });

    [Theory]
    [InlineData(SteamGuardMethod.Email, "p***r@example.com", "p***r@example.com")]
    [InlineData(SteamGuardMethod.AuthenticatorApp, null, "Steam Mobile App")]
    public Task CodePromptNamesWhereTheCodeIs(SteamGuardMethod method, string? hint, string expected) => app.RunAsync(async () =>
    {
        var prompt = new SteamPromptViewModel();

        var request = prompt.RequestGuardCodeAsync(new SteamGuardChallenge(method, hint, false), CancellationToken.None);
        await AppHarness.WaitForAsync(() => prompt.IsAskingCode);

        Assert.Contains(expected, prompt.CodeInstruction, StringComparison.Ordinal);
        prompt.Close();
        Assert.Null(await request);
    });
}
