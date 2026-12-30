using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Redirector;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class ConfigurationTests : IDisposable
{
    private static readonly ServerDefaults Defaults = new("https://official.lithium.test", new PhotonSettings { RealtimeAppId = TestComponents.PhotonRealtime });

    private readonly TestWorkspace _workspace = new();

    [Fact]
    public void FirstRunUsesDefaults()
    {
        var config = Resolved();

        Assert.Equal("https://official.lithium.test", config.ServerUrl);
        Assert.Equal(TestComponents.PhotonRealtime, config.Photon.RealtimeAppId);
        Assert.Equal(_workspace.Paths.DefaultInstallDirectory, config.InstallDirectory);
        Assert.Equal(LaunchMode.Screen, config.LaunchMode);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var expected = TestComponents.Config("/games/lithium") with { LaunchMode = LaunchMode.VR, CustomLaunchFlags = "-windowed" };
        Store().Save(expected);

        Assert.Equal(expected, Resolved());
        Assert.Contains("\"LaunchMode\": \"VR\"", File.ReadAllText(_workspace.Paths.ConfigFile), StringComparison.Ordinal);
    }

    [Fact]
    public void UnchangedDefaultsAreNotFrozenIntoTheUserFile()
    {
        Store().Save(Resolved());
        var moved = new ConfigStore(_workspace.Paths, Defaults with { ServerUrl = "https://moved.lithium.test" });

        Assert.Equal("https://moved.lithium.test", moved.Resolve(moved.Load().Overrides, null).ServerUrl);
    }

    [Fact]
    public void BrokenFileIsKeptAndReplacedByDefaults()
    {
        _workspace.Write("app/launcher-config.json", "{ not json");

        var result = Store().Load();

        Assert.NotNull(result.Warning);
        Assert.Equal(new LauncherConfig(), result.Overrides);
        Assert.True(File.Exists(_workspace.Paths.ConfigFile + ".invalid"));
    }

    [Theory]
    [InlineData("https://play.lithium.test", "https://play.lithium.test")]
    [InlineData("play.lithium.test", "https://play.lithium.test")]
    [InlineData("  https://PLAY.lithium.test/  ", "https://play.lithium.test")]
    [InlineData("https://play.lithium.test:443", "https://play.lithium.test")]
    [InlineData("https://192.168.1.20", "https://192.168.1.20")]
    public void ValidServerAddressesAreNormalized(string input, string expected)
    {
        var evaluation = ServerUrlPolicy.Evaluate(input);

        Assert.True(evaluation.IsUsable);
        Assert.Equal(expected, ServerUrlPolicy.ToOrigin(evaluation.Address!));
    }

    [Theory]
    [InlineData("http://play.lithium.test")]
    [InlineData("ftp://play.lithium.test")]
    [InlineData("https://play.lithium.test:8443")]
    [InlineData("https://play.lithium.test/api")]
    [InlineData("https://play.lithium.test/?a=b")]
    [InlineData("https://user:pass@play.lithium.test")]
    [InlineData("https://lithium.example")]
    [InlineData("https://ns.rec.net")]
    [InlineData("https://")]
    public void AddressesTheGameCannotUseAreRejected(string input) => Assert.NotNull(ServerUrlPolicy.Evaluate(input).Error);

    [Fact]
    public void CommittedServerDefaultsAreValid()
    {
        var defaults = ServerDefaults.LoadEmbedded();

        Assert.True(defaults.ServerUrl.Length == 0 || ServerUrlPolicy.Evaluate(defaults.ServerUrl).IsUsable);
    }

    [Theory]
    [InlineData("""{"serverUrl":"http://insecure.test"}""")]
    [InlineData("not json")]
    public void InvalidServerDefaultsAreRejected(string json) => Assert.Throws<LauncherException>(() => ServerDefaults.Parse(json));

    [Fact]
    public void LaunchFlagsRespectQuotes() =>
        Assert.Equal(["-a", "b c", "", "--d=e f"], LaunchFlagParser.Parse("-a \"b c\"  \"\" --d=\"e f\""));

    [Fact]
    public void UnmatchedQuoteIsRejected() => Assert.Throws<LauncherException>(() => LaunchFlagParser.Parse("-a \"b"));

    [Fact]
    public void DangerousInstallFoldersAreRejected()
    {
        Assert.NotNull(InstallDirectoryPolicy.Validate(""));
        Assert.NotNull(InstallDirectoryPolicy.Validate("relative/folder"));
        Assert.NotNull(InstallDirectoryPolicy.Validate(Path.GetPathRoot(_workspace.Root)));
        Assert.NotNull(InstallDirectoryPolicy.Validate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.NotNull(InstallDirectoryPolicy.Validate(Path.Combine(_workspace.Root, "steamapps", "common", "RecRoom")));
        Assert.Null(InstallDirectoryPolicy.Validate(_workspace.GameDirectory));
    }

    [Fact]
    public void FoldersWithUnrelatedFilesAreNotPopulated()
    {
        _workspace.Write("game/holiday-photo.jpg", "x");

        Assert.False(InstallDirectoryPolicy.IsSafeToPopulate(_workspace.GameDirectory));
    }

    [Fact]
    public async Task RedirectorConfigIsGenerated()
    {
        var path = Path.Combine(_workspace.Root, "net.rec.plugin.cfg");
        var config = TestComponents.Config(_workspace.GameDirectory);

        await RedirectorConfig.WriteAsync(path, config);

        var expected = $"""
            [Server]

            RecNet NameServer Host = https://play.lithium.test

            [Photon]

            App Id Realtime = {TestComponents.PhotonRealtime}
            App Id Voice = {TestComponents.PhotonVoice}
            App Id Chat = {TestComponents.PhotonChat}

            [Advanced]

            Debug = false
            Suppress DUID Mismatch = true
            Simulate DUID Mismatch = false
            Corrupt Stored DUID = false


            """.ReplaceLineEndings("\n");
        Assert.Equal(expected, await File.ReadAllTextAsync(path));
        Assert.True(RedirectorConfig.IsCurrent(path, config));
        Assert.False(RedirectorConfig.IsCurrent(path, config with { ServerUrl = "https://other.lithium.test" }));
    }

    [Fact]
    public void ExistingRedirectorChoicesSurviveAndDebugIsForcedOff()
    {
        const string Existing = """
            ## Settings file was created by plugin RecNet Plugin v1.0.0

            [Advanced]

            # Setting type: Boolean
            Debug = true
            Suppress DUID Mismatch = true

            [Signing]
            Disable Signature Verification = true
            """;

        var merged = BepInExConfigFile.Merge(Existing, RedirectorConfig.GetRequiredSettings(TestComponents.Config("/game")));
        var values = BepInExConfigFile.Read(merged);

        Assert.Equal("false", values[("Advanced", "Debug")]);
        Assert.Equal("true", values[("Advanced", "Suppress DUID Mismatch")]);
        Assert.Equal("true", values[("Signing", "Disable Signature Verification")]);
        Assert.Contains("# Setting type: Boolean", merged, StringComparison.Ordinal);
        Assert.Equal(merged, BepInExConfigFile.Merge(merged, RedirectorConfig.GetRequiredSettings(TestComponents.Config("/game"))));
    }

    [Theory]
    [InlineData("Suppress DUID Mismatch = false")]
    [InlineData("Suppress DUID Mismatch = true\nSimulate DUID Mismatch = true")]
    [InlineData("Suppress DUID Mismatch = true\nCorrupt Stored DUID = true")]
    [InlineData("")]
    public async Task NewPlayersNeverMeetTheDeviceIdCheck(string advanced)
    {
        var config = TestComponents.Config(_workspace.GameDirectory);
        var path = Path.Combine(_workspace.Root, "net.rec.plugin.cfg");
        await RedirectorConfig.WriteAsync(path, config);
        var kept = (await File.ReadAllTextAsync(path)).Split("Suppress DUID Mismatch")[0];
        await File.WriteAllTextAsync(path, kept + advanced);
        Assert.False(RedirectorConfig.IsCurrent(path, config));

        await RedirectorConfig.WriteAsync(path, config);

        var values = BepInExConfigFile.Read(await File.ReadAllTextAsync(path));
        Assert.Equal("true", values[("Advanced", "Suppress DUID Mismatch")]);
        Assert.Equal("false", values[("Advanced", "Simulate DUID Mismatch")]);
        Assert.Equal("false", values[("Advanced", "Corrupt Stored DUID")]);
        Assert.True(RedirectorConfig.IsCurrent(path, config));
    }

    [Fact]
    public void ConfigValuesCannotInjectNewLines() => Assert.Throws<LauncherException>(() =>
        BepInExConfigFile.Merge("", [new BepInExSetting("Server", "Host", "a\n[Advanced]\nDebug = true")]));

    [Fact]
    public void InvalidPhotonIdIsRejected()
    {
        var config = TestComponents.Config("/game") with { Photon = new PhotonSettings { RealtimeAppId = "not-a-guid" } };

        Assert.Throws<LauncherException>(() => RedirectorConfig.GetRequiredSettings(config));
    }

    public void Dispose() => _workspace.Dispose();

    private ConfigStore Store() => new(_workspace.Paths, Defaults);

    private LauncherConfig Resolved() => Store().Resolve(Store().Load().Overrides, null);
}
