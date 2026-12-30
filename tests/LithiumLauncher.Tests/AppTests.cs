using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("App")]
public sealed class AppTests(HeadlessApp app)
{
    [Fact]
    public Task NewPlayerSeesOneInstallButtonAndNoJargon() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Install);

        Assert.Equal("Install LithiumRR", harness.Main.Play.PrimaryLabel);
        Assert.True(harness.Main.Play.PrimaryCommand.CanExecute(null));
        Assert.False(harness.Main.Play.ShowModes);
        AssertNoJargon(harness.VisibleText);
        harness.Capture("play-first-run");
    });

    [Fact]
    public Task InstallButtonDoesEverythingAndTurnsIntoPlay() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Install);
        var prompt = harness.Main.SteamPrompt;

        var running = harness.Main.Play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => prompt.IsAskingCredentials);
        Assert.Equal(PlayStage.Installing, harness.Main.Play.Stage);
        Assert.Same(harness.Main.Play, harness.Main.SelectedPage.Content);
        prompt.Username = "player_one";
        prompt.Password = "correct-horse-battery";
        prompt.SubmitCredentialsCommand.Execute(null);
        await running;

        Assert.Null(harness.Main.Setup.Failure);
        Assert.Equal(PlayStage.Ready, harness.Main.Play.Stage);
        Assert.Equal("Play", harness.Main.Play.PrimaryLabel);
        Assert.True(harness.Main.Play.ShowModes);
        Assert.Contains(TestComponents.PhotonRealtime, ReadGameConfig(harness), StringComparison.Ordinal);
        AssertPlayPageShows(harness, "Files verified. Ready to go.");
        AssertNoJargon(harness.VisibleText);
    });

    [Fact]
    public Task InstallProgressIsOneBar() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        harness.Main.Setup.Activity = InstallActivity.DownloadingGame;
        harness.Main.Setup.Overall = 0.43;
        harness.Main.Setup.IsBusy = true;

        Assert.True(harness.Main.Play.IsInstalling);
        Assert.Equal("43%", harness.Main.Play.ProgressText);
        Assert.Equal("Downloading Rec Room from Steam…", harness.Main.Play.ActivityText);
        AssertNoJargon(harness.VisibleText);
        harness.Capture("play-installing");
    });

    [Fact]
    public Task ScreenReadersHearTheNamesOfThePages() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();

        var names = harness.Window.GetVisualDescendants()
            .OfType<ListBoxItem>()
            .Where(item => item.DataContext is NavigationItem)
            .Select(item => ControlAutomationPeer.CreatePeerForElement(item).GetName());

        Assert.Equal(["Play", "Settings", "Repair & Details", "Verify Trust"], names);
    });

    [Theory]
    [InlineData(AppHarness.NotReadyConfig)]
    [InlineData(null)]
    public Task PlayWaitsForTheServerAndUnlocksByItself(string? remoteConfig) => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(remoteConfig, gameInstalled: true);
        await harness.StartAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Install);
        Assert.Equal("Finish install", harness.Main.Play.PrimaryLabel);
        Assert.Contains("Multiplayer setup in progress on server", harness.Main.Play.Hint, StringComparison.Ordinal);

        await harness.Main.Play.PrimaryCommand.ExecuteAsync(null);

        Assert.Equal(PlayStage.Waiting, harness.Main.Play.Stage);
        Assert.False(harness.Main.Play.PrimaryCommand.CanExecute(null));
        Assert.False(harness.Main.Play.HasProblem);
        Assert.Contains("Multiplayer setup in progress on server", harness.VisibleText, StringComparison.Ordinal);
        AssertNoJargon(harness.VisibleText);
        harness.Capture("play-waiting");

        harness.SetRemoteConfig(AppHarness.ReadyConfig);
        await harness.Main.Play.RefreshStatusAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Setup.IsReady);

        Assert.Equal(PlayStage.Ready, harness.Main.Play.Stage);
        Assert.Null(harness.Main.Setup.Failure);
        Assert.Contains(TestComponents.PhotonVoice, ReadGameConfig(harness), StringComparison.Ordinal);
    });

    [Fact]
    public Task CancelledInstallIsNotShownAsAProblem() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Install);

        var running = harness.Main.Play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Main.SteamPrompt.IsAskingCredentials);
        harness.Main.Play.CancelCommand.Execute(null);
        await running;

        Assert.Equal(PlayStage.Install, harness.Main.Play.Stage);
        Assert.Contains("cancelled", harness.Main.Play.Hint, StringComparison.Ordinal);
        Assert.False(harness.Main.Play.HasProblem);
        Assert.False(harness.Main.Play.HasTechnicalDetails);
        AssertPlayPageShows(harness, "Install LithiumRR");
        Assert.True(harness.Main.Play.PrimaryCommand.CanExecute(null));
        harness.Capture("play-cancelled");

        harness.Main.Play.OpenDetailsCommand.Execute(null);
        Assert.Same(harness.Main.Setup, harness.Main.SelectedPage.Content);
    });

    [Fact]
    public Task MissingServerAddressIsReported() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness(configured: false);
        await harness.StartAsync();

        Assert.Equal("No server set", harness.Main.Play.StatusLabel);
        Assert.Empty(harness.Http.Requests);
    });

    [Fact]
    public Task ServerFieldsAreHiddenUntilAdvancedIsOpened() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        harness.Open(harness.Main.Settings);
        var settings = harness.Main.Settings;

        Assert.False(settings.IsAdvancedOpen);
        Assert.False(settings.HasCustomServer);
        Assert.Contains("Advanced (Custom Server)", harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("Photon App IDs\nRealtime", harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("Server address", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("settings");

        settings.IsAdvancedOpen = true;
        Assert.Contains("Photon App IDs\nRealtime", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Server address", harness.VisibleText, StringComparison.Ordinal);
        Assert.Equal("", settings.PhotonRealtime);
        Assert.Equal("", settings.ServerUrl);
        harness.Capture("settings-advanced");
    });

    [Fact]
    public Task SavingSettingsDoesNotFreezeAutomaticValues() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        Assert.Equal(TestComponents.PhotonRealtime, harness.Services.Config.Photon.RealtimeAppId);

        harness.Main.Settings.CustomLaunchFlags = "-windowed";
        harness.Main.Settings.SaveCommand.Execute(null);
        harness.Main.Play.IsVrMode = true;

        var saved = File.ReadAllText(harness.Workspace.Paths.ConfigFile);
        Assert.Contains("-windowed", saved, StringComparison.Ordinal);
        Assert.DoesNotContain(TestComponents.PhotonRealtime, saved, StringComparison.Ordinal);
        Assert.DoesNotContain("play.lithium.test", saved, StringComparison.Ordinal);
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
        Assert.Equal("Play", harness.Main.Play.PrimaryLabel);
        Assert.Equal("Online", harness.Main.Play.StatusLabel);
        Assert.Equal("128", harness.Main.Play.PlayersText);
        Assert.Equal("Golden Trophy", harness.Main.Play.ChallengeTitle);
        harness.Capture("play-ready");
        harness.Open(harness.Main.Setup);
        harness.Capture("details");
        harness.Open(harness.Main.Trust);
        await AppHarness.WaitForAsync(() => harness.Main.Trust.Components.Count == 4 && harness.Main.Trust.LauncherSha256.Length == 64);
        Assert.Equal(["Verified", "Verified", "Verified", "Checked on use"], harness.Main.Trust.Components.Select(item => item.StateLabel));
        harness.Capture("trust");
    });

    [Fact]
    public Task SteamSignInIsRequestedAndForgotten() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        harness.Open(harness.Main.Setup);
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
    public Task SteamGuardIsAnnouncedAndPhoneApprovalCanBecomeACode() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        harness.Open(harness.Main.Setup);
        var prompt = harness.Main.SteamPrompt;

        var running = harness.Main.Setup.StartCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => FocusedBox(harness) == "Steam account name");
        Assert.Contains("Steam Guard comes next.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("steam-sign-in");
        prompt.Username = "mobile_waits";
        prompt.Password = "correct-horse-battery";
        prompt.SubmitCredentialsCommand.Execute(null);

        await AppHarness.WaitForAsync(() => prompt.IsWaitingForMobile);
        harness.Capture("steam-phone");
        prompt.TypeCodeCommand.Execute(null);

        await AppHarness.WaitForAsync(() => FocusedBox(harness) == "Steam Guard code");
        Assert.False(prompt.IsWaitingForMobile);
        prompt.GuardCode = "R2D2C";
        prompt.SubmitCodeCommand.Execute(null);
        await running;

        Assert.Null(harness.Main.Setup.Failure);
        Assert.False(prompt.IsOpen);
        Assert.True(harness.Main.Play.IsReady);
    });

    [Fact]
    public Task WaitingForThePhoneCanBeCancelledInTheWindow() => app.RunAsync(async () =>
    {
        using var harness = new AppHarness();
        await harness.StartAsync();
        var prompt = harness.Main.SteamPrompt;

        var running = harness.Main.Setup.StartCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => prompt.IsAskingCredentials);
        prompt.Username = "mobile_waits";
        prompt.Password = "correct-horse-battery";
        prompt.SubmitCredentialsCommand.Execute(null);
        await AppHarness.WaitForAsync(() => prompt.IsWaitingForMobile);
        prompt.StopWaitingCommand.Execute(null);
        await running;

        Assert.False(prompt.IsOpen);
        Assert.True(harness.Main.Setup.WasCancelled);
        Assert.False(harness.Main.Play.IsReady);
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
        harness.Open(harness.Main.Settings);
        var settings = harness.Main.Settings;

        settings.ServerUrl = "http://insecure.test";
        settings.SaveCommand.Execute(null);
        Assert.NotNull(settings.Error);
        Assert.True(settings.IsAdvancedOpen);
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
        harness.Open(harness.Main.Trust);
        await AppHarness.WaitForAsync(() => harness.Main.Trust.LauncherSha256.Length == 64);
        harness.Capture(publicRelease ? "trust-public" : "trust-private");

        var text = harness.VisibleText;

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

    private static string? FocusedBox(AppHarness harness) =>
        harness.Window.FocusManager?.GetFocusedElement() is TextBox box ? AutomationProperties.GetName(box) : null;

    private static string ReadGameConfig(AppHarness harness) => File.ReadAllText(Path.Combine(
        harness.Services.Config.InstallDirectory,
        harness.Services.Manifest.Redirector.ConfigFile!));

    private static void AssertPlayPageShows(AppHarness harness, string expected)
    {
        Assert.Contains(expected, harness.VisibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("Leave this window open", harness.VisibleText, StringComparison.Ordinal);
    }

    private static void AssertNoJargon(string text) => Assert.All(
        ["Photon", "BepInEx", "redirector", "DepotDownloader", "plugin", "App ID"],
        word => Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase));
}
