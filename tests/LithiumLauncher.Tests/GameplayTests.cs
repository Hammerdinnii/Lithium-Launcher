using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LithiumGameplay;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class GameplayTests
{
    public const string LiveConfig = """
        {
          "schemaVersion": 1,
          "modifiers": { "doubleTokens": true, "extremeQuestWeekend": false },
          "events": { "active": [{ "title": "Token Rush", "description": "Every match pays double.", "modifiers": ["doubleTokens"], "startsAt": "2026-12-26T00:00:00.000Z", "endsAt": "2099-01-01T00:00:00.000Z", "repeatsWeekly": false }], "upcoming": [] },
          "mutators": [
            { "id": "extreme_golden_trophy", "title": "Extreme Golden Trophy", "description": "Tougher, faster enemies and fewer revives.", "roomId": 12, "roomName": "GoldenTrophy", "kind": "extreme", "enabled": false,
              "parameters": { "enemyHealthMultiplier": { "type": "number", "default": 1.5, "min": 1, "max": 3 }, "revivesPerPlayer": { "type": "integer", "default": 3, "min": 0, "max": 10 } } },
            { "id": "ranked_paintball", "title": "Ranked Paintball", "description": "Equal teams, a fixed clock and a rating on the line.", "roomId": 10, "roomName": "Paintball", "kind": "ranked", "enabled": true,
              "parameters": { "teamSize": { "type": "integer", "default": 3, "min": 1, "max": 4 }, "matchSeconds": { "type": "integer", "default": 600, "min": 180, "max": 1800 } } }
          ],
          "competitive": {
            "season": { "id": "2026-S4", "startsAt": "2026-10-01T00:00:00.000Z", "endsAt": "2099-01-01T00:00:00.000Z" },
            "startingRating": 1000,
            "tiers": [{ "name": "Bronze", "minRating": 0 }],
            "modes": [
              { "mode": "paintball", "title": "Paintball", "minimumSeconds": 180, "teams": 2, "maxTeamSize": 4, "rooms": [{ "roomId": 10, "roomName": "Paintball", "parSeconds": null }, { "roomId": 11, "roomName": "PaintballVR", "parSeconds": null }] },
              { "mode": "timed-quest", "title": "Timed Quests", "minimumSeconds": 300, "teams": 1, "maxTeamSize": 4, "rooms": [{ "roomId": 12, "roomName": "GoldenTrophy", "parSeconds": 1200 }] }
            ]
          },
          "news": { "headline": { "title": "Ranked season is here", "summary": "Climb from Bronze to Lithium.", "moreInfoUrl": "https://play.lithium.test/www/leaderboards", "publishedAt": "2026-12-30T00:00:00.000Z" }, "devlog": null }
        }
        """;

    private const string Address = "https://play.lithium.test/lithium/gameplay/config";

    private static readonly HudKeys Keys = new("F8", "F9", "F10", "F7", "F6", "F11");

    private readonly StubHttpHandler _http = new();
    private TimeSpan _now = TimeSpan.FromHours(5);

    [Fact]
    public void LiveConfigIsRead()
    {
        var config = Parse(LiveConfig);

        Assert.True(config.DoubleTokens);
        Assert.False(config.ExtremeQuestWeekend);
        Assert.Null(config.Spotlight);
        Assert.Equal("2026-S4", config.Season!.Id);
        Assert.Equal("Ranked season is here", config.Headline!.Title);
        Assert.Equal("Token Rush", Assert.Single(config.ActiveEvents).Title);
        Assert.Equal(2, config.Mutators.Count);
        Assert.Equal(3, config.RankedRooms.Count);
        Assert.Equal(MutatorKind.Extreme, config.Mutators[0].Kind);
        Assert.Equal(1.5, config.Mutators[0].Parameters["enemyHealthMultiplier"].Value);
        Assert.Equal(TimeSpan.FromMinutes(10), config.Mutators[1].MatchLength);
    }

    [Theory]
    [InlineData("\"Crescendo\"", "Crescendo")]
    [InlineData("""{"title":"Room of the week","roomName":"Crescendo"}""", "Room of the week")]
    [InlineData("""{"roomName":"Crescendo","roomId":38,"extra":[1,2]}""", "Crescendo")]
    [InlineData("null", null)]
    [InlineData("5", null)]
    [InlineData("""{"roomId":38}""", null)]
    [InlineData("""{"activity":"soccer","title":"Soccer","multiplier":2,"startsAt":"2026-12-28T00:00:00.000Z","endsAt":"2027-01-04T00:00:00.000Z","isOverride":false,"rooms":[{"roomId":17,"roomName":"Soccer"}]}""", "Soccer 2×")]
    [InlineData("""{"title":"Soccer","multiplier":1.5}""", "Soccer 1.5×")]
    [InlineData("""{"title":"Soccer","multiplier":1}""", "Soccer")]
    [InlineData("""{"title":"Soccer","multiplier":-2}""", "Soccer")]
    [InlineData("""{"title":"Soccer","multiplier":1e300}""", "Soccer")]
    [InlineData("""{"title":"Soccer","multiplier":"2"}""", "Soccer")]
    [InlineData("""{"multiplier":2}""", null)]
    public void NewFieldsAreOptional(string spotlight, string? expected) =>
        Assert.Equal(expected, Parse($$"""{"schemaVersion":1,"spotlight":{{spotlight}},"somethingNew":{"a":[1]} }""").Spotlight);

    [Fact]
    public void EverySectionMayBeMissingOrBroken()
    {
        foreach (var json in new[]
        {
            """{"schemaVersion":1}""",
            """{"schemaVersion":1,"modifiers":null,"events":null,"mutators":null,"competitive":null,"news":null}""",
            """{"schemaVersion":1,"modifiers":[],"events":{"active":{}},"mutators":{},"competitive":{"season":5,"modes":[1,null,{"title":"x","rooms":[null,{}]}]},"news":{"headline":"text"}}""",
            """{"schemaVersion":1,"modifiers":{"doubleTokens":"yes"},"mutators":[null,5,{},{"id":"x"},{"id":"\uD800","roomId":1}],"events":{"active":[{"title":""}]}}"""
        })
        {
            var config = Parse(json);
            Assert.False(config.DoubleTokens);
            Assert.Empty(config.Mutators);
            Assert.Empty(config.ActiveEvents);
            Assert.Empty(config.RankedRooms);
            Assert.Null(config.Season);
            Assert.Null(config.Headline);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("<html>")]
    [InlineData("""{"schemaVersion":2}""")]
    [InlineData("""{"schemaVersion":"1"}""")]
    public void UnknownVersionsAreRejected(string json) => Assert.ThrowsAny<JsonException>(() => Parse(json));

    [Theory]
    [InlineData(2, 2)]
    [InlineData(99, 3)]
    [InlineData(-5, 1)]
    [InlineData(double.NaN, 1.5)]
    [InlineData(double.PositiveInfinity, 3)]
    [InlineData(double.NegativeInfinity, 1)]
    public void NumbersStayInsideTheirBounds(double value, double expected) =>
        Assert.Equal(expected, MutatorParameter.Create(false, 1.5, 1, 3)!.Clamp(value));

    [Fact]
    public void WholeNumbersStayWhole()
    {
        var parameter = MutatorParameter.Create(true, 2.5, 0.5, 9.9)!;

        Assert.Equal(3, parameter.Value);
        Assert.Equal(1, parameter.Clamp(0.2));
        Assert.Equal(9, parameter.Clamp(9.8));
    }

    [Fact]
    public void DefaultOutsideTheBoundsIsClamped() => Assert.Equal(3, MutatorParameter.Create(false, 500, 1, 3)!.Value);

    [Theory]
    [InlineData("""{"type":"number","default":1,"min":3,"max":1}""")]
    [InlineData("""{"type":"integer","default":1,"min":1.2,"max":1.8}""")]
    [InlineData("""{"type":"text","default":1,"min":0,"max":1}""")]
    [InlineData("""{"type":"number","default":1e999,"min":0,"max":1}""")]
    [InlineData("""{"type":"number","min":0,"max":1}""")]
    [InlineData("""{"type":"number","default":"1","min":0,"max":1}""")]
    [InlineData("5")]
    public void UnusableParametersAreDropped(string parameter) => Assert.Empty(Assert.Single(Parse(
        $$$"""{"schemaVersion":1,"mutators":[{"id":"x","roomId":1,"enabled":true,"parameters":{"p":{{{parameter}}}}}]}""").Mutators).Parameters);

    [Theory]
    [InlineData("10", null, "ranked_paintball")]
    [InlineData("10", "Renamed", "ranked_paintball")]
    [InlineData(null, "paintball", "ranked_paintball")]
    [InlineData(null, "^Paintball", "ranked_paintball")]
    [InlineData("99", "Paintball", null)]
    [InlineData("12", "GoldenTrophy", null)]
    [InlineData("", "", null)]
    [InlineData(null, null, null)]
    [InlineData("-1", null, null)]
    [InlineData("ten", null, null)]
    public void OnlyTheEnabledMutatorOfTheCurrentRoomIsActive(string? id, string? name, string? expected) =>
        Assert.Equal(expected, Parse(LiveConfig).FindActiveMutator(CurrentRoom.Create(id, name))?.Id);

    [Fact]
    public void RoomOfThePreviousSessionIsIgnored()
    {
        var rooms = new RoomTracker();

        rooms.Update("10", "Paintball", "yesterday");
        Assert.Null(rooms.Current);
        rooms.Update("10", "Paintball", "yesterday");
        Assert.Null(rooms.Current);
        rooms.Update("10", "Paintball", "now");
        Assert.Equal(10, rooms.Current?.Id);
        rooms.Update("", "", "");
        Assert.Null(rooms.Current);
    }

    [Fact]
    public void FirstRoomEverIsFound()
    {
        var rooms = new RoomTracker();

        rooms.Update(null, null, null);
        rooms.Update("2", "RecCenter", "now");

        Assert.Equal("RecCenter", rooms.Current?.Name);
    }

    [Fact]
    public async Task UnchangedConfigIsNotDownloadedTwice()
    {
        var asked = new List<string>();
        _http.Respond(Address, request =>
        {
            asked.Add(request.Headers.IfNoneMatch.ToString());
            return request.Headers.IfNoneMatch.Count > 0
                ? new HttpResponseMessage(HttpStatusCode.NotModified)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(LiveConfig, Encoding.UTF8, "application/json"),
                    Headers = { ETag = new EntityTagHeaderValue("\"abc\"") }
                };
        });
        var client = Client();

        Assert.Null(client.Current);
        Assert.Equal(ConfigRefresh.Updated, await client.RefreshAsync());
        var first = client.Current;
        Assert.Equal(ConfigRefresh.Unchanged, await client.RefreshAsync());

        Assert.Same(first, client.Current);
        Assert.Equal(["", "\"abc\""], asked);
    }

    [Fact]
    public async Task ServerProblemsKeepTheLastConfig()
    {
        var client = Client();
        _http.Json(Address, LiveConfig);
        await client.RefreshAsync();
        var known = client.Current;

        _http.Json(Address, "not json");
        Assert.Equal(ConfigRefresh.Unavailable, await client.RefreshAsync());
        _http.Json(Address, LiveConfig, HttpStatusCode.InternalServerError);
        Assert.Equal(ConfigRefresh.Unavailable, await client.RefreshAsync());
        _http.Json(Address, "{\"schemaVersion\":1,\"x\":\"" + new string('x', GameplayConfigClient.MaxBytes) + "\"}");
        Assert.Equal(ConfigRefresh.Unavailable, await client.RefreshAsync());
        _http.Hang(Address);
        Assert.Equal(ConfigRefresh.Unavailable, await client.RefreshAsync());

        Assert.NotNull(known);
        Assert.Same(known, client.Current);
    }

    [Fact]
    public async Task OfflineStartIsQuickAndQuiet()
    {
        var client = Client();

        Assert.Equal(ConfigRefresh.Unavailable, await client.RefreshAsync());

        Assert.Null(client.Current);
    }

    [Fact]
    public async Task ClosingTheGameStopsTheRequest()
    {
        _http.Hang(Address);
        using var closing = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new GameplayConfigClient(_http.CreateClient(), new Uri("https://play.lithium.test/")).RefreshAsync(closing.Token));
    }

    [Fact]
    public void TimerStartsStopsAndContinues()
    {
        var timer = Timer();
        Assert.False(timer.HasTime);

        timer.Toggle();
        _now += TimeSpan.FromSeconds(90);
        Assert.True(timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(90), timer.Elapsed);

        timer.Toggle();
        _now += TimeSpan.FromMinutes(10);
        Assert.False(timer.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(90), timer.Elapsed);

        timer.Toggle();
        _now += TimeSpan.FromSeconds(5);
        Assert.Equal(TimeSpan.FromSeconds(95), timer.Elapsed);

        timer.Reset();
        Assert.False(timer.IsRunning);
        Assert.False(timer.HasTime);
        Assert.Equal(TimeSpan.Zero, timer.Elapsed);
    }

    [Fact]
    public void ClockThatJumpsBackNeverShowsNegativeTime()
    {
        var timer = Timer();
        timer.Toggle();
        _now -= TimeSpan.FromMinutes(1);

        Assert.Equal(TimeSpan.Zero, timer.Elapsed);
    }

    [Theory]
    [InlineData(0, "0:00.0")]
    [InlineData(-5, "0:00.0")]
    [InlineData(59.99, "0:59.9")]
    [InlineData(60, "1:00.0")]
    [InlineData(3599.95, "59:59.9")]
    [InlineData(3661.25, "1:01:01.2")]
    public void ClocksAreEasyToRead(double seconds, string expected) => Assert.Equal(expected, GameText.Clock(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void HudShowsTheRankedRoomAndItsMatchLength()
    {
        var timer = Timer();
        timer.Toggle();
        _now += TimeSpan.FromSeconds(65);

        var text = Hud(Parse(LiveConfig), CurrentRoom.Create("10", null), timer);

        Assert.Contains("Season 2026-S4", text, StringComparison.Ordinal);
        Assert.Contains("Double tokens are on", text, StringComparison.Ordinal);
        Assert.Contains("Event: Token Rush", text, StringComparison.Ordinal);
        Assert.Contains("News: Ranked season is here", text, StringComparison.Ordinal);
        Assert.Contains("Ranked Paintball", text, StringComparison.Ordinal);
        Assert.Contains("1:05.0   match 10:00", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Extreme", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HudShowsParInATimedQuest()
    {
        var text = Hud(Parse(LiveConfig), CurrentRoom.Create("12", "GoldenTrophy"), Timer());

        Assert.Contains("Ranked room: Timed Quests", text, StringComparison.Ordinal);
        Assert.Contains("0:00.0   par 20:00", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Extreme Golden Trophy", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HudIsHonestAboutExtremeRooms()
    {
        var text = Hud(Parse(LiveConfig.Replace("\"enabled\": false", "\"enabled\": true", StringComparison.Ordinal)), CurrentRoom.Create("12", null), Timer());

        Assert.Contains("Extreme Golden Trophy", text, StringComparison.Ordinal);
        Assert.Contains(HudContent.ExtremeNote, text.ReplaceLineEndings(" "), StringComparison.Ordinal);
        Assert.DoesNotContain("Tougher, faster enemies", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("A short headline", 1)]
    [InlineData("A much longer headline that does not fit on one row of the overlay", 2)]
    [InlineData("NoSpacesAtAllNoSpacesAtAllNoSpacesAtAllNoSpacesAtAllNoSpacesAtAll", 2)]
    [InlineData("word word word word word word word word word word word word word word word word word word word word word word word word word word word word word word word", 3)]
    public void LongNewsIsSplitIntoRows(string headline, int rows)
    {
        var config = new GameplayConfig { Headline = new NewsPost(headline, null, null) };

        var lines = HudContent.Build(config, null, Speedrun(Timer()), Keys, hasMenuTheme: true).Where(line => line.Tone == HudTone.Normal).ToArray();

        Assert.Equal(rows, lines.Length);
        Assert.All(lines, line => Assert.InRange(line.Text.Length, 1, 46));
    }

    [Fact]
    public void SmallTextFitsMoreOnOneRow()
    {
        const string description = "Equal teams, a fixed clock and a rating on the line.";
        var config = new GameplayConfig { Mutators = [new Mutator("ranked-paintball", "Ranked Paintball", description, 10, null, MutatorKind.Ranked, true, new Dictionary<string, MutatorParameter>())] };

        var lines = HudContent.Build(config, CurrentRoom.Create("10", "Paintball"), Speedrun(Timer()), Keys, hasMenuTheme: true);

        Assert.Contains(new HudLine(description, HudTone.Muted), lines);
    }

    [Fact]
    public void HudWorksWithoutAServer()
    {
        var timer = Timer();
        timer.Toggle();
        _now += TimeSpan.FromSeconds(1);
        timer.Toggle();

        var text = Hud(null, null, timer);

        Assert.Contains("Live info is not available right now.", text, StringComparison.Ordinal);
        Assert.Contains("0:01.0   stopped", text, StringComparison.Ordinal);
        Assert.Contains("F9 start or stop", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Server]\r\n\r\n## The host\r\nRecNet NameServer Host = https://play.lithium.test\r\n", "https://play.lithium.test/")]
    [InlineData("[Photon]\nRecNet NameServer Host = https://wrong.test\n[Server]\nRecNet NameServer Host=https://play.lithium.test/x?y", "https://play.lithium.test/")]
    [InlineData("[Server]\nRecNet NameServer Host = http://play.lithium.test", null)]
    [InlineData("[Server]\nRecNet NameServer Host = https://a:b@play.lithium.test", null)]
    [InlineData("[Server]\nRecNet NameServer Host =", null)]
    [InlineData("", null)]
    public void ServerAddressComesFromTheRedirectorSettings(string settings, string? expected) =>
        Assert.Equal(expected, ServerAddress.Find(settings)?.ToString());

    [Fact]
    public void ServerTextIsMadeSafeToDraw()
    {
        Assert.Equal("a b", GameText.Clean(" a\u202E\n\tb ", 10));
        Assert.Null(GameText.Clean("\u200B \n", 10));
        Assert.Equal("ab…", GameText.Clean("ab🎉🎉", 4));
    }

    private static GameplayConfig Parse(string json) => GameplayConfigParser.Parse(Encoding.UTF8.GetBytes(json));

    [Theory]
    [InlineData(true, "Menu theme: on   (F7 or click here)")]
    [InlineData(false, "Menu theme: off   (F7 or click here)")]
    public void OverlayHasASwitchForDarkMenus(bool isOn, string expected)
    {
        var line = Assert.Single(HudContent.Build(null, null, Speedrun(Timer()), Keys, isOn), line => line.Action == HudAction.MenuTheme);
        Assert.Equal(expected, line.Text);
        Assert.Equal(HudTone.Switch, line.Tone);
    }

    private static string Hud(GameplayConfig? config, CurrentRoom? room, MatchTimer timer) =>
        string.Join('\n', HudContent.Build(config, room, Speedrun(timer), Keys, hasMenuTheme: true).Select(line => line.Text));

    private MatchTimer Timer() => new(() => _now);

    private static SpeedrunTimer Speedrun(MatchTimer timer) => new(timer, new PersonalBests(null), isOn: true);

    private GameplayConfigClient Client() => new(_http.CreateClient(), new Uri("https://play.lithium.test/"), TimeSpan.FromMilliseconds(300));
}
