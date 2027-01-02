using System.Text;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("App")]
public sealed class AppLiveTests(HeadlessApp app)
{
    private const string Server = "https://play.lithium.test";
    private const string GameplayUrl = $"{Server}/lithium/gameplay/config";
    private const string PluginUrl = $"{Server}/files/LithiumGameplay.dll";

    private static readonly byte[] Library = Encoding.UTF8.GetBytes("gameplay");

    [Fact]
    public Task LiveNewsShowsTheHeadlineAndLinks() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        harness.Http.Json(GameplayUrl, GameplayTests.LiveConfig);
        await harness.StartAsync();
        var live = harness.Main.Play.Live;

        Assert.Contains("Ranked season is here", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Climb from Bronze to Lithium.", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Double tokens are on  ·  Season 2026-S4 ends in", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-live");

        Assert.Equal("Read more", live.NewsLabel);
        live.OpenNewsCommand.Execute(null);
        Assert.Equal($"{Server}/www/leaderboards", harness.Shell.Opened?.ToString());
        live.OpenRoomsCommand.Execute(null);
        Assert.Equal($"{Server}/rooms", harness.Shell.Opened?.ToString());
        live.OpenLeaderboardsCommand.Execute(null);
        Assert.Equal($"{Server}/leaderboards", harness.Shell.Opened?.ToString());
        live.OpenTermsCommand.Execute(null);
        Assert.Equal($"{Server}/www/terms", harness.Shell.Opened?.ToString());
        live.OpenPrivacyCommand.Execute(null);
        Assert.Equal($"{Server}/www/privacy", harness.Shell.Opened?.ToString());
    });

    [Fact]
    public Task TheSpotlightShowsItsMultiplier() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        harness.Http.Json(GameplayUrl, GameplayTests.LiveConfig.Replace(
            "\"schemaVersion\": 1,",
            """ "schemaVersion": 1, "spotlight": { "activity": "soccer", "title": "Soccer", "multiplier": 2 },""",
            StringComparison.Ordinal));
        await harness.StartAsync();

        Assert.Contains("Spotlight: Soccer 2×", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Terms", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Privacy", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-live-spotlight");
    });

    [Fact]
    public Task QuietServerStillShowsTheSeason() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        harness.Http.Json(GameplayUrl, """{"schemaVersion":1,"competitive":{"season":{"id":"2026-S4","endsAt":"2099-01-01T00:00:00.000Z"}},"news":{"headline":null,"devlog":null}}""");
        await harness.StartAsync();

        Assert.Contains("LithiumRR is live", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Season 2026-S4 ends in", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("News", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-live-quiet");
        harness.Main.Play.Live.OpenNewsCommand.Execute(null);
        Assert.Equal($"{Server}/news", harness.Shell.Opened?.ToString());
    });

    [Fact]
    public Task LiveNewsDisappearsWithTheServer() => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        Assert.False(harness.Main.Play.Live.IsVisible);
        Assert.DoesNotContain("Create account", harness.VisibleText, StringComparison.Ordinal);

        harness.Http.Json(GameplayUrl, GameplayTests.LiveConfig);
        await harness.Main.Play.RefreshStatusAsync();
        Assert.True(harness.Main.Play.Live.IsVisible);

        harness.Http.Json(GameplayUrl, "oops", System.Net.HttpStatusCode.BadGateway);
        await harness.Main.Play.RefreshStatusAsync();
        Assert.False(harness.Main.Play.Live.IsVisible);
    });

    [Fact]
    public Task LinksFollowACustomServer() => app.RunAsync(async () =>
    {
        const string Other = "https://other.lithium.test";
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        await harness.StartAsync();
        harness.Services.SaveOverrides(harness.Services.Overrides with { ServerUrl = Other });
        var live = harness.Main.Play.Live;

        live.CreateAccountCommand.Execute(null);
        harness.Main.Account.OpenBrowserCommand.Execute(null);
        Assert.Equal($"{Other}/register", harness.Shell.Opened?.ToString());
        live.OpenRoomsCommand.Execute(null);
        Assert.Equal($"{Other}/rooms", harness.Shell.Opened?.ToString());
        live.OpenLeaderboardsCommand.Execute(null);
        Assert.Equal($"{Other}/leaderboards", harness.Shell.Opened?.ToString());
        live.OpenNewsCommand.Execute(null);
        Assert.Equal($"{Other}/news", harness.Shell.Opened?.ToString());
    });

    [Theory]
    [InlineData("https://evil.test/www/news")]
    [InlineData("http://play.lithium.test/www/news")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("")]
    public Task NewsCannotOpenOtherSites(string link) => app.RunAsync(async () =>
    {
        using var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        harness.Http.Json(GameplayUrl, GameplayTests.LiveConfig.Replace($"{Server}/www/leaderboards", link, StringComparison.Ordinal));
        await harness.StartAsync();

        harness.Main.Play.Live.OpenNewsCommand.Execute(null);

        Assert.Equal("News", harness.Main.Play.Live.NewsLabel);
        Assert.Equal($"{Server}/news", harness.Shell.Opened?.ToString());
    });

    [Fact]
    public Task PlayInstallsTheServersPluginFirst() => app.RunAsync(async () =>
    {
        using var harness = await ReadyAsync(required: true);
        harness.Http.Bytes(PluginUrl, Library);

        var playing = harness.Main.Play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Playing);

        Assert.Equal(Library, File.ReadAllBytes(PluginPath(harness)));
        harness.Games.Current!.Exit(0);
        await playing;

        harness.Open(harness.Main.Trust);
        await harness.Main.Trust.RefreshCommand.ExecuteAsync(null);
        Assert.Null(harness.Main.Trust.UnexpectedLibraries);
        Assert.True(harness.Main.Trust.Components.Single(item => item.Name == "LithiumGameplay").IsVerified);
        harness.Capture("trust-plugin");
    });

    [Fact]
    public Task TamperedRequiredPluginStopsTheLaunch() => app.RunAsync(async () =>
    {
        using var harness = await ReadyAsync(required: true);
        harness.Http.Bytes(PluginUrl, Encoding.UTF8.GetBytes("tampered"));

        await harness.Main.Play.PrimaryCommand.ExecuteAsync(null);

        Assert.Null(harness.Games.Started);
        Assert.True(harness.Main.Play.HasProblem);
        Assert.Contains("is not the file the server promised", harness.Main.Play.Hint, StringComparison.Ordinal);
        Assert.False(File.Exists(PluginPath(harness)));
        harness.Capture("play-plugin-rejected");
    });

    [Fact]
    public Task MissingOptionalPluginDoesNotStopTheGame() => app.RunAsync(async () =>
    {
        using var harness = await ReadyAsync(required: false);

        var playing = harness.Main.Play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Playing);

        Assert.Contains("Rec Room is running without LithiumGameplay", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("play-plugin-skipped");
        harness.Games.Current!.Exit(0);
        await playing;
    });

    [Fact]
    public Task PlayerCanSwitchOptionalAddOnsOff() => app.RunAsync(async () =>
    {
        using var harness = await ReadyAsync(required: false);
        harness.Http.Bytes(PluginUrl, Library);
        var settings = harness.Main.Settings;
        harness.Open(settings);
        Assert.True(settings.OptionalPlugins);
        Assert.Contains("Use optional LithiumRR add-ons", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("settings-add-ons");

        settings.OptionalPlugins = false;
        settings.SaveCommand.Execute(null);
        var playing = harness.Main.Play.PrimaryCommand.ExecuteAsync(null);
        await AppHarness.WaitForAsync(() => harness.Main.Play.Stage == PlayStage.Playing);
        harness.Games.Current!.Exit(0);
        await playing;

        Assert.False(File.Exists(PluginPath(harness)));
        Assert.False(new ConfigStore(harness.Workspace.Paths, ServerDefaults.Empty).Load().Overrides.OptionalPlugins);
    });

    [Fact]
    public Task CustomServersCannotInstallPlugins() => app.RunAsync(async () =>
    {
        using var harness = await ReadyAsync(required: true);
        const string Other = "https://other.lithium.test";
        harness.Http.Json($"{Other}/launcher/config.json", Config(required: true));

        harness.Services.SaveOverrides(harness.Services.Overrides with { ServerUrl = Other });
        await harness.Services.RefreshRemoteConfigAsync();

        Assert.Empty(harness.Services.Plugins);
    });

    private static async Task<AppHarness> ReadyAsync(bool required)
    {
        var harness = AppHarness.ForPlayer(Config(required), gameInstalled: true);
        await harness.InstallAsync();
        return harness;
    }

    private static string Config(bool required) => AppHarness.ReadyConfig.Replace(
        "\"readyForPlay\": true",
        $$"""
        "readyForPlay": true,
        "plugins": [{ "id": "LithiumGameplay", "version": "1.1.0", "downloadUrl": "{{PluginUrl}}", "sha256": "{{TestArchives.Sha256(Library)}}", "required": {{(required ? "true" : "false")}}, "enabled": true }]
        """,
        StringComparison.Ordinal);

    private static string PluginPath(AppHarness harness) =>
        Path.Combine(harness.Services.Config.InstallDirectory, "BepInEx", "plugins", "LithiumGameplay.dll");
}
