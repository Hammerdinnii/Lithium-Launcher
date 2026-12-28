using System.Net;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class RemoteConfigTests : IDisposable
{
    private const string Server = "https://play.lithium.test";
    private const string ConfigUrl = $"{Server}/launcher/config.json";
    private const string OwnId = "77777777-aaaa-4bbb-8ccc-888888888888";
    private const string BuiltInId = "99999999-aaaa-4bbb-8ccc-000000000000";

    private static readonly PhotonSettings ServerPhoton = new()
    {
        RealtimeAppId = TestComponents.PhotonRealtime,
        VoiceAppId = TestComponents.PhotonVoice,
        ChatAppId = TestComponents.PhotonChat
    };

    private static readonly ServerDefaults BuiltIn = new(Server, new PhotonSettings
    {
        RealtimeAppId = BuiltInId,
        VoiceAppId = BuiltInId,
        ChatAppId = BuiltInId
    });

    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();

    [Fact]
    public void ReadyConfigIsParsed()
    {
        var config = Parse(AppHarness.ReadyConfig);

        Assert.True(config.ReadyForPlay);
        Assert.Equal(ServerPhoton, config.Photon);
    }

    [Fact]
    public void UnknownFieldsAreIgnored() => Assert.True(Parse($$"""
        {
          "schemaVersion": 3,
          "baseUrl": "https://elsewhere.test",
          "readyForPlay": true,
          "photon": { "realtimeAppId": "{{OwnId}}", "voiceAppId": " {{OwnId}} ", "region": "us" }
        }
        """).ReadyForPlay);

    [Fact]
    public void ChatIdIsOptional()
    {
        var config = Parse($$"""{"readyForPlay":true,"photon":{"realtimeAppId":"{{OwnId}}","voiceAppId":"{{OwnId}}","chatAppId":""} }""");

        Assert.True(config.Photon.IsComplete);
        Assert.Equal("", config.Photon.ChatAppId);
    }

    [Theory]
    [InlineData(AppHarness.NotReadyConfig)]
    [InlineData("""{"readyForPlay":false}""")]
    [InlineData("""{"readyForPlay":false,"photon":{"realtimeAppId":null,"voiceAppId":null,"chatAppId":null}}""")]
    [InlineData($$"""{"readyForPlay":false,"photon":{"realtimeAppId":"{{OwnId}}","voiceAppId":"{{OwnId}}"} }""")]
    public void ServerThatIsNotReadyGivesNoIds(string json)
    {
        var config = Parse(json);

        Assert.False(config.ReadyForPlay);
        Assert.Equal(new PhotonSettings(), config.Photon);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("<html></html>")]
    [InlineData("""{"readyForPlay":"soon"}""")]
    [InlineData("""{"readyForPlay":true}""")]
    [InlineData("""{"readyForPlay":true,"photon":{"realtimeAppId":"nope","voiceAppId":"nope"}}""")]
    [InlineData($$"""{"readyForPlay":true,"photon":{"realtimeAppId":"{{OwnId}}"} }""")]
    [InlineData($$"""{"readyForPlay":true,"photon":{"realtimeAppId":"{{OwnId}}","voiceAppId":"00000000-0000-0000-0000-000000000000"} }""")]
    [InlineData($$"""{"readyForPlay":true,"photon":{"realtimeAppId":"{{OwnId}}","voiceAppId":"{{OwnId}}","chatAppId":"nope"} }""")]
    public void UnusableConfigsAreRejected(string json) => Assert.ThrowsAny<JsonException>(() => Parse(json));

    [Fact]
    public void PlayersOwnValueBeatsTheServerAndTheBuiltInDefaults()
    {
        var overrides = new LauncherConfig { Photon = new PhotonSettings { RealtimeAppId = OwnId } };

        var photon = Store().Resolve(overrides, new RemoteConfig(true, ServerPhoton)).Photon;

        Assert.Equal(ServerPhoton with { RealtimeAppId = OwnId }, photon);
    }

    [Fact]
    public void ServerBeatsTheBuiltInDefaults() =>
        Assert.Equal(ServerPhoton, Store().Resolve(new LauncherConfig(), new RemoteConfig(true, ServerPhoton)).Photon);

    [Fact]
    public void BuiltInDefaultsAreUsedWhenTheServerNeverAnswered() =>
        Assert.Equal(BuiltIn.Photon, Store().Resolve(new LauncherConfig(), null).Photon);

    [Fact]
    public void ServerThatIsNotReadyBeatsTheBuiltInDefaults()
    {
        var notReady = Parse(AppHarness.NotReadyConfig);

        Assert.False(Store().Resolve(new LauncherConfig(), notReady).Photon.IsComplete);
        Assert.True(Store().Resolve(new LauncherConfig { Photon = ServerPhoton }, notReady).Photon.IsComplete);
    }

    [Fact]
    public void ServerCannotChangeTheAddressPlayersConnectTo()
    {
        var remote = Parse($$"""{"readyForPlay":true,"baseUrl":"https://elsewhere.test","photon":{"realtimeAppId":"{{OwnId}}","voiceAppId":"{{OwnId}}"} }""");

        Assert.Equal(Server, Store().Resolve(new LauncherConfig(), remote).ServerUrl);
    }

    [Fact]
    public async Task ValidAnswerIsCachedForTheNextStart()
    {
        var fetched = await Source(new StubHttpHandler().Json(ConfigUrl, AppHarness.ReadyConfig)).FetchAsync(Server);
        var offline = Source(new StubHttpHandler());

        Assert.Equal(new RemoteConfig(true, ServerPhoton), fetched);
        Assert.Null(await offline.FetchAsync(Server));
        Assert.Equal(fetched, offline.LoadCached(Server));
    }

    [Fact]
    public async Task NewestValidAnswerReplacesTheCache()
    {
        await Source(new StubHttpHandler().Json(ConfigUrl, AppHarness.ReadyConfig)).FetchAsync(Server);
        await Source(new StubHttpHandler().Json(ConfigUrl, AppHarness.NotReadyConfig)).FetchAsync(Server);

        Assert.False(Source(new StubHttpHandler()).LoadCached(Server)!.ReadyForPlay);
    }

    [Theory]
    [InlineData("not json", HttpStatusCode.OK)]
    [InlineData("""{"readyForPlay":true}""", HttpStatusCode.OK)]
    [InlineData("""{"error":"not_found"}""", HttpStatusCode.NotFound)]
    [InlineData(AppHarness.NotReadyConfig, HttpStatusCode.InternalServerError)]
    [InlineData(AppHarness.NotReadyConfig, HttpStatusCode.Redirect)]
    public async Task BadAnswerKeepsTheLastValidOne(string body, HttpStatusCode code)
    {
        await Source(new StubHttpHandler().Json(ConfigUrl, AppHarness.ReadyConfig)).FetchAsync(Server);
        var source = Source(new StubHttpHandler().Json(ConfigUrl, body, code));

        Assert.Null(await source.FetchAsync(Server));
        Assert.True(source.LoadCached(Server)!.ReadyForPlay);
    }

    [Fact]
    public async Task CacheBelongsToOneServer()
    {
        var source = Source(new StubHttpHandler().Json(ConfigUrl, AppHarness.ReadyConfig));
        await source.FetchAsync(Server);

        Assert.Null(source.LoadCached("https://other.lithium.test"));
        Assert.NotNull(source.LoadCached("PLAY.lithium.test"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"Server":"https://play.lithium.test","Config":{"readyForPlay":"maybe"}}""")]
    [InlineData("""{"Server":"https://play.lithium.test"}""")]
    public async Task DamagedCacheIsIgnoredAndReplaced(string content)
    {
        _workspace.Write("app/server-config.json", content);
        var source = Source(new StubHttpHandler().Json(ConfigUrl, AppHarness.ReadyConfig));

        Assert.Null(source.LoadCached(Server));
        Assert.NotNull(await source.FetchAsync(Server));
        Assert.True(source.LoadCached(Server)!.ReadyForPlay);
    }

    [Fact]
    public async Task SlowOrOversizedAnswersAreGivenUpOn()
    {
        var slow = new RemoteConfigSource(new StubHttpHandler().Hang(ConfigUrl).CreateClient(), _workspace.Paths, _log, TimeSpan.FromMilliseconds(100));
        var huge = Source(new StubHttpHandler().Json(ConfigUrl, "{\"readyForPlay\":false,\"x\":\"" + new string('x', LauncherHttp.MaxStatusResponseBytes) + "\"}"));

        Assert.Null(await slow.FetchAsync(Server));
        Assert.Null(await huge.FetchAsync(Server));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://play.lithium.test")]
    public async Task UnusableAddressIsNeverContacted(string address)
    {
        var handler = new StubHttpHandler();

        Assert.Null(await Source(handler).FetchAsync(address));
        Assert.Null(Source(handler).LoadCached(address));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CallerCancellationIsHonoured()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Source(new StubHttpHandler().Hang(ConfigUrl)).FetchAsync(Server, cancelled.Token));
    }

    public void Dispose() => _workspace.Dispose();

    private static RemoteConfig Parse(string json) => RemoteConfig.Parse(Encoding.UTF8.GetBytes(json));

    private ConfigStore Store() => new(_workspace.Paths, BuiltIn);

    private RemoteConfigSource Source(StubHttpHandler handler) => new(handler.CreateClient(), _workspace.Paths, _log);
}
