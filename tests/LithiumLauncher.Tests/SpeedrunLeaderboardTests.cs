using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using LithiumGameplay;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class SpeedrunLeaderboardTests
{
    private const string Secret = StaffClientTests.Secret;
    private const string Server = "https://play.lithium.test/lithium/";
    private const string Submit = Server + "speedruns/submit";
    private const string Me = Server + "speedruns/me";
    private const string Verified = """{"ok":true,"status":"verified","activityKey":"GoldenTrophy","category":"solo","timeMs":600000,"isPersonalBest":true,"rank":3,"bestTimeMs":600000}""";
    private const string Quarantined = """{"ok":true,"status":"quarantined","activityKey":"GoldenTrophy","category":"solo","timeMs":600000,"isPersonalBest":false,"rank":null,"bestTimeMs":null}""";
    private const string Ranks = """
        {"accountId":1,"username":"Ada","season":"2027-S1",
         "bests":[{"activityKey":"GoldenTrophy","title":"Golden Trophy","category":"solo","timeMs":600000,"time":"10:00.00","rank":3,"entries":12,"achievedRank":"","date":"2027-01-02T12:10:00.000Z"},
                  {"activityKey":"IsleOfLostSkulls","title":"Isle of Lost Skulls","category":"duo","timeMs":900500,"time":"15:00.50","rank":1,"entries":1,"achievedRank":"A","date":"2027-01-02T12:10:00.000Z"}],
         "pending":[{"activityKey":"StuntRunner","title":"Stunt Runner","category":"solo","timeMs":80000,"time":"01:20.00","date":"2027-01-02T12:10:00.000Z"}],
         "recent":[]}
        """;

    private static readonly DateTimeOffset Noon = new(2027, 1, 2, 13, 0, 0, TimeSpan.FromHours(1));
    private static readonly SessionToken Token = SessionToken.Create(Secret)!;
    private static readonly SpeedrunSubmission Run = new("GoldenTrophy", "solo", 600_000, "", Noon, Noon + TimeSpan.FromMinutes(10), ServerHttp.ClientVersion);

    private readonly StubHttpHandler _http = new();
    private readonly FakeLogin _login = new();
    private readonly SpeedrunDesk _desk;
    private TimeSpan _now = TimeSpan.FromMinutes(1);

    public SpeedrunLeaderboardTests() => _desk = new SpeedrunDesk(Client(), _login, () => _now);

    [Fact]
    public async Task TheRequestIsWhatTheServerExpects()
    {
        string? body = null;
        HttpRequestHeaders? headers = null;
        _http.Respond(Submit, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
            (body, headers) = (request.Content.ReadAsStringAsync().Result, request.Headers);
            return Json(Verified);
        });

        var reply = await Client().SubmitAsync(Token, Run);

        Assert.Equal(new SubmitReply(SpeedrunOutcome.Done, 3), reply);
        Assert.Equal(
            """{"activityKey":"GoldenTrophy","category":"solo","timeMs":600000,"achievedRank":"","startedAt":"2027-01-02T12:00:00.000Z","finishedAt":"2027-01-02T12:10:00.000Z","clientVersion":"1.4.0"}""",
            body);
        Assert.Equal($"Bearer {Secret}", headers!.Authorization!.ToString());
        Assert.DoesNotContain(Secret, body, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTimedPlaceHasItsTrack()
    {
        var scenes = new[] { "Quest_additive", "Quest_Goblin2_additive", "Quest_Scifi_Additive", "Quest_Pirate1_additive", "Quest_Dracula1_additive", "StuntRunner_additive" };

        var tracks = scenes.Select(scene => SpeedrunTrack.Of(GamePlaces.Find(scene))!.Key).ToArray();

        Assert.Equal(new[] { "GoldenTrophy", "CrimsonCauldron", "Jumbotron", "IsleOfLostSkulls", "Crescendo", "StuntRunner" }, tracks);
        Assert.Equal(SpeedrunTrack.All.Select(track => track.Key), tracks);
        Assert.All(scenes, scene => Assert.Equal(GamePlaces.Find(scene).Title, SpeedrunTrack.Of(GamePlaces.Find(scene))!.Title));
        Assert.Null(SpeedrunTrack.Of(GamePlaces.Find("paintball")));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, SpeedrunOutcome.Refused)]
    [InlineData(HttpStatusCode.Forbidden, SpeedrunOutcome.Refused)]
    [InlineData(HttpStatusCode.Unauthorized, SpeedrunOutcome.SignedOut)]
    [InlineData(HttpStatusCode.NotFound, SpeedrunOutcome.Unavailable)]
    [InlineData(HttpStatusCode.Redirect, SpeedrunOutcome.Unavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, SpeedrunOutcome.NoAnswer)]
    [InlineData(HttpStatusCode.BadGateway, SpeedrunOutcome.NoAnswer)]
    public async Task ARefusalIsNotAnError(HttpStatusCode status, SpeedrunOutcome outcome)
    {
        _http.Json(Submit, """{"error":"x","message":"y"}""", status);
        _http.Json(Me, """{"error":"x","message":"y"}""", status);

        Assert.Equal(new SubmitReply(outcome), await Client().SubmitAsync(Token, Run));
        Assert.Equal(new RanksReply(outcome), await Client().GetRanksAsync(Token, 1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"ok":true}""")]
    [InlineData("""{"ok":true,"status":"maybe","activityKey":"GoldenTrophy","category":"solo","timeMs":600000}""")]
    [InlineData("""{"ok":false,"status":"verified","activityKey":"GoldenTrophy","category":"solo","timeMs":600000}""")]
    [InlineData("""{"ok":true,"status":"verified","activityKey":"Crescendo","category":"solo","timeMs":600000,"rank":1}""")]
    [InlineData("""{"ok":true,"status":"verified","activityKey":"GoldenTrophy","category":"duo","timeMs":600000,"rank":1}""")]
    [InlineData("""{"ok":true,"status":"verified","activityKey":"GoldenTrophy","category":"solo","timeMs":1,"rank":1}""")]
    public async Task AnAnswerThatDoesNotFitIsNotBelieved(string json)
    {
        _http.Json(Submit, json);
        _http.Json(Me, json);

        Assert.Equal(SpeedrunOutcome.Unavailable, (await Client().SubmitAsync(Token, Run)).Outcome);
        Assert.Null((await Client().GetRanksAsync(Token, 1)).Ranks);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-4")]
    [InlineData("1.5")]
    [InlineData("\"3\"")]
    [InlineData("99999999999")]
    public async Task AStrangePlaceIsLeftOut(string rank)
    {
        _http.Json(Submit, Verified.Replace("\"rank\":3", $"\"rank\":{rank}", StringComparison.Ordinal));

        Assert.Equal(new SubmitReply(SpeedrunOutcome.Done), await Client().SubmitAsync(Token, Run));
    }

    [Fact]
    public async Task AnAnswerWithTheLoginInItIsDropped()
    {
        _http.Json(Submit, Verified.Replace("\"ok\":true", $"\"ok\":true,\"echo\":\"{Secret}\"", StringComparison.Ordinal));

        Assert.Equal(SpeedrunOutcome.Unavailable, (await Client().SubmitAsync(Token, Run)).Outcome);
    }

    [Fact]
    public async Task ASlowServerIsNotWaitedFor()
    {
        _http.Hang(Submit);

        var reply = await new SpeedrunLeaderboardClient(_http.CreateClient(), new Uri(Server), TimeSpan.FromMilliseconds(50)).SubmitAsync(Token, Run);

        Assert.Equal(SpeedrunOutcome.NoAnswer, reply.Outcome);
    }

    [Theory]
    [InlineData("http://play.lithium.test/")]
    [InlineData("ftp://play.lithium.test/")]
    public void TheLoginOnlyGoesOverHttps(string address) => Assert.Throws<ArgumentException>(() => new SpeedrunLeaderboardClient(_http.CreateClient(), new Uri(address)));

    [Fact]
    public async Task OnlyTheConfiguredServerIsAsked()
    {
        _http.Json(Submit, Verified);
        _http.Json(Me, Ranks);
        var client = new SpeedrunLeaderboardClient(_http.CreateClient(), new Uri("https://play.lithium.test/some/other/path?x=1"));

        await client.SubmitAsync(Token, Run);
        await client.GetRanksAsync(Token, 1);

        Assert.Equal(new[] { Submit, Me }, _http.Requests);
    }

    [Fact]
    public async Task ANewBestShowsItsGlobalPlace()
    {
        _http.Json(Submit, Verified);
        _login.LogIn(1);

        _desk.Finish(Result());
        Assert.Equal("Saved locally - your rank follows in a moment", _desk.Line);
        Assert.Empty(_http.Requests);
        await SendAsync();

        Assert.Equal("PB Saved! Global #3 (Solo)", _desk.Line);
        Assert.Equal(0, _desk.Unsent);
        Pass(TimeSpan.FromMinutes(20));
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task AnotherTimeShowsItsPlaceToo()
    {
        _http.Json(Submit, Verified.Replace("\"rank\":3", "\"rank\":12", StringComparison.Ordinal));
        _login.LogIn(1);

        _desk.Finish(Result(isSaved: false));
        await SendAsync();

        Assert.Equal("Time Submitted - Rank #12 (Solo)", _desk.Line);
    }

    [Fact]
    public async Task AHeldTimeIsWaitingAndNotRanked()
    {
        _http.Json(Submit, Quarantined);
        _login.LogIn(1);

        _desk.Finish(Result());
        await SendAsync();

        Assert.Equal("Saved locally - pending rank verification", _desk.Line);
        Assert.Equal(0, _desk.Unsent);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Saved locally - this server has no ranks yet")]
    [InlineData(HttpStatusCode.BadRequest, "Saved locally - this time is not ranked")]
    [InlineData(HttpStatusCode.Forbidden, "Saved locally - this time is not ranked")]
    public async Task AFinalNoIsNotTriedAgain(HttpStatusCode status, string line)
    {
        _http.Json(Submit, "{}", status);
        _login.LogIn(1);

        _desk.Finish(Result());
        await SendAsync();
        Pass(TimeSpan.FromMinutes(20));

        Assert.Equal(line, _desk.Line);
        Assert.Single(_http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task ASilentServerIsTriedAgainAndThenLeftAlone(HttpStatusCode status)
    {
        _http.Json(Submit, "", status);
        _login.LogIn(1);
        _desk.Finish(Result());
        await SendAsync();
        Assert.Equal("Saved locally - pending rank verification", _desk.Line);

        for (var second = 0; second < 1200; second++)
        {
            Pass(TimeSpan.FromSeconds(1));
            await UntilAsync(() => !_desk.IsBusy);
        }

        Assert.Equal("Saved locally - the server did not answer", _desk.Line);
        Assert.InRange(_http.Requests.Count, 3, 6);
        Assert.Equal(0, _desk.Unsent);
    }

    [Fact]
    public async Task ATimeThatCouldNotBeSentFollowsLater()
    {
        _login.LogIn(1);
        _desk.Finish(Result());
        await SendAsync();
        Assert.Equal(1, _desk.Unsent);

        _http.Json(Submit, Verified);
        Pass(SpeedrunDesk.FirstRetry);
        await UntilAsync(() => _desk.Unsent == 0);

        Assert.Equal("PB Saved! Global #3 (Solo)", _desk.Line);
    }

    [Fact]
    public async Task AResultThatIsTakenBackInTimeIsNeverSent()
    {
        _http.Json(Submit, Verified);
        _login.LogIn(1);
        _desk.Finish(Result());
        Pass(SpeedrunDesk.UndoWindow - TimeSpan.FromSeconds(1));

        _desk.TakeBack();
        Pass(TimeSpan.FromMinutes(5));
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal("", _desk.Line);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task ASentTimeThatIsTakenBackSaysSo()
    {
        _http.Json(Submit, Verified);
        _login.LogIn(1);
        _desk.Finish(Result());
        await SendAsync();

        _desk.TakeBack();

        Assert.Equal("Taken back here. The sent time stays online.", _desk.Line);
    }

    [Fact]
    public void ARunWithoutProofStaysOnThePc()
    {
        _login.LogIn(1);

        _desk.Finish(Result() with { Proof = null, IsHandTimed = true });
        Assert.Equal("Saved locally - only full auto timer runs are ranked", _desk.Line);
        _desk.Finish(Result() with { Proof = null });
        Assert.Equal("Saved locally - the players here could not be counted", _desk.Line);
        _desk.Finish(Result(isSaved: false) with { Proof = null, IsHandTimed = true });
        Assert.Equal("Only full auto timer runs are ranked", _desk.Line);

        Pass(TimeSpan.FromHours(1));
        Assert.Equal(0, _desk.Unsent);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public void WithoutALoginNothingIsSent()
    {
        _desk.Finish(Result());
        Pass(TimeSpan.FromHours(1));

        Assert.Equal("Saved locally - sign in to get a rank", _desk.Line);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void ATimeNeverGoesToAnotherAccount(int next)
    {
        _http.Json(Submit, Verified);
        _login.LogIn(1);
        _desk.Finish(Result());

        _login.LogIn(next);
        Pass(TimeSpan.FromHours(1));

        Assert.Equal(0, _desk.Unsent);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task OnlyAFewTimesWaitForTheServer()
    {
        _login.LogIn(1);
        for (var run = 0; run < 20; run++)
        {
            _desk.Finish(Result());
        }

        Assert.Equal(SpeedrunDesk.MaxWaiting, _desk.Unsent);
        await UntilAsync(() => !_desk.IsBusy);
    }

    [Fact]
    public async Task ThePanelShowsThePlacesOfOneCategory()
    {
        _http.Json(Me, Ranks);
        _login.LogIn(1);
        var panel = Assert.Single(SpeedrunPanels.Build(_desk));
        Assert.Equal("My Speedrun Ranks", panel.Title);
        Assert.False(panel.IsExpanded());

        panel.Toggle();
        Assert.Equal("Loading...", Text(panel));
        await UntilAsync(() => !_desk.IsBusy);

        Assert.True(panel.IsExpanded());
        Assert.Equal(
            """
            Golden Trophy: 10:00.0, #3 of 12
            Crimson Cauldron: no time yet
            Rise of Jumbotron: no time yet
            Isle of Lost Skulls: no time yet
            Crescendo: no time yet
            Stunt Runner: no time yet
            1 time is waiting for a check.
            """.ReplaceLineEndings("\n"),
            Text(panel));

        Controls(panel).Single(control => control.Text() == "Duo").Press!();
        Assert.Contains("Isle of Lost Skulls: 15:00.5, #1 of 1", Text(panel), StringComparison.Ordinal);
        Assert.Equal("Duo", Assert.Single(Controls(panel), control => control.IsChosen?.Invoke() == true).Text());

        panel.Toggle();
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task ThePanelIsReadOnlyAndFitsTheFontOfTheMenus()
    {
        _http.Json(Me, Ranks);
        _login.LogIn(1);
        var panel = Assert.Single(SpeedrunPanels.Build(_desk));
        panel.Toggle();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.All(Controls(panel).Select(control => control.Text()).Append(Text(panel)).Append(panel.Title), text => Assert.All(text, character => Assert.True(character is '\n' or >= ' ' and <= '~')));
        Assert.Equal(new[] { "Solo", "Duo", "Trio", "Squad", "Refresh" }, Controls(panel).Select(control => control.Text()));
        foreach (var control in Controls(panel))
        {
            control.Press!();
            await UntilAsync(() => !_desk.IsBusy);
        }

        Assert.Equal(new[] { Me, Me }, _http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "This server has no speedrun ranks yet.")]
    [InlineData(HttpStatusCode.Unauthorized, "Your login is not valid any more.")]
    [InlineData(HttpStatusCode.BadGateway, "The server did not answer. Try again.")]
    public async Task ThePanelExplainsWhyThereIsNothing(HttpStatusCode status, string message)
    {
        _http.Json(Me, "", status);
        _login.LogIn(1);
        var panel = Assert.Single(SpeedrunPanels.Build(_desk));

        panel.Toggle();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal(message, Text(panel));
    }

    [Fact]
    public async Task TheRanksOfAnotherAccountAreNotShown()
    {
        _http.Json(Me, Ranks);
        _login.LogIn(2);
        _desk.Toggle();
        await UntilAsync(() => !_desk.IsBusy);
        Assert.Null(_desk.Ranks);

        _login.LogIn(1);
        _desk.Refresh();
        await UntilAsync(() => !_desk.IsBusy);
        Assert.NotNull(_desk.Ranks);

        _login.LogIn(-1);
        _desk.Tick();
        Assert.Null(_desk.Ranks);
    }

    [Fact]
    public async Task ANewPlaceShowsInTheOpenPanel()
    {
        _http.Json(Me, Ranks);
        _http.Json(Submit, Verified);
        _login.LogIn(1);
        _desk.Toggle();
        await UntilAsync(() => !_desk.IsBusy);

        _desk.Finish(Result());
        await SendAsync();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal(new[] { Me, Submit, Me }, _http.Requests);
    }

    [Fact]
    public void ThePanelFollowsTheRegistry() => Assert.Empty(SpeedrunPanels.Build(_desk, new LithiumFeatureRegistry()));

    [Fact]
    public async Task TheLoginIsNeverShownAnywhere()
    {
        _http.Json(Submit, Verified);
        _http.Json(Me, Ranks);
        _login.LogIn(1);
        _desk.Toggle();
        _desk.Finish(Result());
        await SendAsync();
        var files = Directory.GetFiles(Environment.CurrentDirectory, "*", SearchOption.TopDirectoryOnly).Length;

        var shown = string.Join('\n', _desk.Line, _desk.Message, Text(Assert.Single(SpeedrunPanels.Build(_desk))), Run.ToString(), _desk.Ranks?.ToString(), _login.ReadToken()!.ToString(), JsonSerializer.Serialize(_login.ReadToken()));

        Assert.DoesNotContain(Secret, shown, StringComparison.Ordinal);
        Assert.Equal(files, Directory.GetFiles(Environment.CurrentDirectory, "*", SearchOption.TopDirectoryOnly).Length);
    }

    private static RunResult Result(bool isSaved = true) => new(GamePlaces.Find("Quest_additive"), TimeSpan.FromMinutes(10), isSaved ? null : TimeSpan.FromMinutes(9), isSaved)
    {
        Proof = new RunProof(Noon, Noon + TimeSpan.FromMinutes(10), SquadCategory.Solo)
    };

    private static string Text(StaffPanel panel) => Assert.Single(panel.Cards).Message();

    private static StaffControl[] Controls(StaffPanel panel) => panel.Cards.SelectMany(card => card.Rows).SelectMany(row => row.Controls).ToArray();

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };

    private SpeedrunLeaderboardClient Client() => new(_http.CreateClient(), new Uri(Server), TimeSpan.FromSeconds(3));

    private void Pass(TimeSpan time)
    {
        _now += time;
        _desk.Tick();
    }

    private async Task SendAsync()
    {
        Pass(SpeedrunDesk.UndoWindow);
        await UntilAsync(() => !_desk.IsBusy);
    }

    private async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(5);
            _desk.Tick();
        }

        Assert.True(condition());
    }

    private sealed class FakeLogin : IGameLogin
    {
        public int AccountId { get; private set; } = -1;

        public void LogIn(int account) => AccountId = account;

        public SessionToken? ReadToken() => AccountId > 0 ? SessionToken.Create(Secret) : null;
    }
}
