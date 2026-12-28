using System.Net;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Status;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class StatusTests
{
    private const string Server = "https://play.lithium.test";
    private const string Healthy = """{"status":"ok"}""";

    private const string FullStatus = """
        {
          "schemaVersion": 1,
          "online": true,
          "playersOnline": 42,
          "playersMax": 200,
          "message": "Welcome back",
          "weeklyChallenge": {
            "title": "Golden Trophy",
            "description": "Win three Quests",
            "reward": "500 tokens",
            "endsAt": "2027-01-04T00:00:00Z"
          },
          "futureField": [1, 2, 3]
        }
        """;

    private const string LithiumServerStatus = """
        {
          "status": "ok",
          "summary": "All 3 checks passed",
          "checkedAt": "2026-12-28T10:44:57.321Z",
          "version": "1.0.0",
          "build": "20230414",
          "startedAt": "2026-12-28T10:09:26.501Z",
          "uptimeSeconds": 2130,
          "checks": [{ "id": "database", "name": "Database", "ok": true, "word": "Answering", "detail": "Replied in 5.64 ms" }],
          "database": { "ok": true, "latencyMs": 5.64, "driver": "better-sqlite3", "schemaVersion": 9 },
          "hub": { "ok": true, "latencyMs": 0.09, "connections": 0 },
          "players": { "online": 7, "registered": 31 },
          "instances": { "active": 2 },
          "weekly": {
            "theme": "Crescendo of the Blood Moon",
            "startsAt": "2026-12-28T00:00:00.000Z",
            "endsAt": "2027-01-04T00:00:00.000Z",
            "challenges": ["Complete Crescendo of the Blood Moon", "Defeat 25 enemies in Crescendo of the Blood Moon"],
            "reward": "Maker Pen (Gold)"
          },
          "costGoal": null,
          "transparency": { "days": 30, "reportsReceived": 0 }
        }
        """;

    [Fact]
    public void FullStatusIsParsed()
    {
        var status = Parse(FullStatus);

        Assert.Equal(ServerState.Online, status.State);
        Assert.Equal(42, status.PlayersOnline);
        Assert.Equal(200, status.PlayersMax);
        Assert.Equal("Welcome back", status.Message);
        Assert.Equal("Golden Trophy", status.WeeklyChallenge!.Title);
        Assert.Equal("Win three Quests", status.WeeklyChallenge.Description);
        Assert.Equal("500 tokens", status.WeeklyChallenge.Reward);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 0, 0, 0, TimeSpan.Zero), status.WeeklyChallenge.EndsAt);
    }

    [Fact]
    public void LithiumServerStatusIsParsed()
    {
        var status = Parse(LithiumServerStatus);

        Assert.Equal(ServerState.Online, status.State);
        Assert.Null(status.Message);
        Assert.Equal(7, status.PlayersOnline);
        Assert.Null(status.PlayersMax);
        Assert.Equal("Crescendo of the Blood Moon", status.WeeklyChallenge!.Title);
        Assert.Equal(
            "Complete Crescendo of the Blood Moon\nDefeat 25 enemies in Crescendo of the Blood Moon",
            status.WeeklyChallenge.Description);
        Assert.Equal("Maker Pen (Gold)", status.WeeklyChallenge.Reward);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 0, 0, 0, TimeSpan.Zero), status.WeeklyChallenge.EndsAt);
    }

    [Fact]
    public void DegradedServerExplainsWhatIsWrong()
    {
        var status = Parse("""{"status":"degraded","summary":"The database is not answering","players":null,"weekly":null}""");

        Assert.Equal(ServerState.Degraded, status.State);
        Assert.Equal("The database is not answering", status.Message);
        Assert.Null(status.PlayersOnline);
        Assert.Null(status.WeeklyChallenge);
    }

    [Fact]
    public void ChallengeGoalsAreLimitedAndBadOnesSkipped()
    {
        var status = Parse("""{"status":"ok","weekly":{"theme":"Paintball","challenges":[1,"a","",null,"b\nc","d","e","f","g"]}}""");

        Assert.Equal("a\nb c\nd\ne\nf", status.WeeklyChallenge!.Description);
    }

    [Fact]
    public void MinimalStatusLeavesDetailsUnknown()
    {
        var status = Parse("""{"online":true}""");

        Assert.Equal(ServerState.Online, status.State);
        Assert.Null(status.PlayersOnline);
        Assert.Null(status.WeeklyChallenge);
    }

    [Theory]
    [InlineData("""{"online":true,"playersOnline":-4}""")]
    [InlineData("""{"online":true,"playersOnline":"many"}""")]
    [InlineData("""{"online":true,"playersOnline":99999999999}""")]
    public void BadPlayerCountIsUnknownRatherThanZero(string json) => Assert.Null(Parse(json).PlayersOnline);

    [Fact]
    public void MaintenanceTakesPriority() =>
        Assert.Equal(ServerState.Maintenance, Parse("""{"online":true,"maintenance":true}""").State);

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"online":"yes"}""")]
    [InlineData("""{"online":"yes","status":"ok"}""")]
    [InlineData("""{"status":"fine"}""")]
    [InlineData("<html></html>")]
    public void ResponsesWithoutAClearStateAreRejected(string json) => Assert.ThrowsAny<JsonException>(() => Parse(json));

    [Fact]
    public void ServerTextIsLimitedAndFlattened()
    {
        var status = Parse(JsonSerializer.Serialize(new { online = true, message = "line\r\n\u001b[31m" + new string('x', 1000) }));

        Assert.True(status.Message!.Length <= 280);
        Assert.DoesNotContain(status.Message, char.IsControl);
    }

    [Fact]
    public async Task HealthyServerIsOnline()
    {
        var status = await GetAsync(new StubHttpHandler().Json($"{Server}/status.json", FullStatus).Json($"{Server}/health", Healthy));

        Assert.Equal(ServerState.Online, status.State);
        Assert.Equal(42, status.PlayersOnline);
    }

    [Fact]
    public async Task FailingHealthCheckMarksTheServerDegraded()
    {
        var status = await GetAsync(new StubHttpHandler()
            .Json($"{Server}/status.json", FullStatus)
            .Json($"{Server}/health", "{}", HttpStatusCode.ServiceUnavailable));

        Assert.Equal(ServerState.Degraded, status.State);
        Assert.Equal(42, status.PlayersOnline);
    }

    [Fact]
    public async Task HealthAloneMeansUpWithoutDetails()
    {
        var status = await GetAsync(new StubHttpHandler()
            .Json($"{Server}/status.json", "missing", HttpStatusCode.NotFound)
            .Json($"{Server}/health", Healthy));

        Assert.Equal(ServerState.Degraded, status.State);
        Assert.Null(status.PlayersOnline);
    }

    [Fact]
    public async Task WebPageIsNotMistakenForAServer()
    {
        var status = await GetAsync(new StubHttpHandler()
            .Json($"{Server}/status.json", "<html>parked</html>")
            .Json($"{Server}/health", "<html>parked</html>"));

        Assert.Equal(ServerState.Offline, status.State);
    }

    [Fact]
    public async Task UnreachableServerIsOffline() =>
        Assert.Equal(ServerState.Offline, (await GetAsync(new StubHttpHandler())).State);

    [Fact]
    public async Task SlowServerTimesOut()
    {
        var handler = new StubHttpHandler().Hang($"{Server}/status.json").Hang($"{Server}/health");
        var client = new LithiumStatusClient(handler.CreateClient(), TimeSpan.FromMilliseconds(100));

        var status = await client.GetStatusAsync(Server);

        Assert.Equal(ServerState.Offline, status.State);
        Assert.Contains("in time", status.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OversizedResponseIsRefused()
    {
        var huge = $$"""{"online":true,"message":"{{new string('x', LauncherHttp.MaxStatusResponseBytes)}}"}""";

        Assert.Equal(ServerState.Offline, (await GetAsync(new StubHttpHandler().Json($"{Server}/status.json", huge))).State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://play.lithium.test")]
    public async Task UnusableAddressIsNeverContacted(string address)
    {
        var handler = new StubHttpHandler();
        var status = await new LithiumStatusClient(handler.CreateClient()).GetStatusAsync(address);

        Assert.Equal(ServerState.NotConfigured, status.State);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CallerCancellationIsHonoured()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var client = new LithiumStatusClient(new StubHttpHandler().Hang($"{Server}/status.json").CreateClient());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetStatusAsync(Server, cancelled.Token));
    }

    private static ServerStatus Parse(string json) => StatusParser.ParseStatus(Encoding.UTF8.GetBytes(json));

    private static Task<ServerStatus> GetAsync(StubHttpHandler handler) =>
        new LithiumStatusClient(handler.CreateClient()).GetStatusAsync(Server);
}
