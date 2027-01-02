using System.Net;
using System.Text;
using System.Text.Json;
using LithiumGameplay;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class StaffClientTests
{
    public const string Secret = "eyJhbGciOiJIUzI1NiJ9.c2VjcmV0LXRva2Vu.Zm9yLXRlc3Rz";

    private const string Server = "https://play.lithium.test/";
    private const string Me = Server + "lithium/staff/me";
    private const int Account = 42;

    private static readonly SessionToken Token = SessionToken.Create(Secret)!;
    private static readonly StaffTarget Nobody = new("nobody");

    private readonly StubHttpHandler _http = new();

    public static TheoryData<string> BrokenAnswers => new()
    {
        "", "null", "[]", "\"admin\"", "{", "{}",
        """{ "role": "admin" }""",
        """{ "role": "admin", "isMod": true, "isAdmin": true }""",
        """{ "role": "admin", "isMod": true, "isAdmin": false, "capabilities": [] }""",
        """{ "role": "admin", "isMod": true, "capabilities": [] }""",
        """{ "role": "admin", "isMod": "true", "isAdmin": "true", "capabilities": [] }""",
        """{ "role": "mod", "isMod": false, "isAdmin": false, "capabilities": [] }""",
        """{ "role": "mod", "isMod": true, "isAdmin": true, "capabilities": [] }""",
        """{ "role": "player", "isMod": true, "isAdmin": true, "capabilities": [] }""",
        """{ "role": "Admin", "isMod": true, "isAdmin": true, "capabilities": [] }""",
        """{ "role": "owner", "isMod": true, "isAdmin": true, "capabilities": [] }""",
        """{ "role": 2, "isMod": true, "isAdmin": true, "capabilities": [] }""",
        """{ "role": ["admin"], "isMod": true, "isAdmin": true, "capabilities": [] }""",
        """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": "all" }""",
        """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [1] }""",
        """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [], "accountId": 43 }""",
        """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [], "accountId": "42" }""",
        """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [] } trailing"""
    };

    public static TheoryData<string, string, string, Func<LithiumStaffClient, Task<StaffReply<object>>>> Actions => new()
    {
        { "mod/players/warn", """{"targetUsername":"bob","reason":"Disruptive behavior"}""", "@bob was warned.", client => client.WarnAsync(Token, "bob", "Disruptive behavior") },
        { "mod/players/temp-ban", """{"targetUsername":"bob","durationMinutes":1440,"reason":"Glitching / Exploits"}""", "@bob is banned for 24 hours.", client => client.TempBanAsync(Token, "bob", 1440, "Glitching / Exploits") },
        { "mod/rooms/unlist", """{"roomId":5000000001,"reason":"Inappropriate room"}""", "The room is unlisted now.", client => client.UnlistRoomAsync(Token, 5000000001, "Inappropriate room") },
        { "mod/leaderboards/clear", """{"targetUsername":"bob","roomId":12,"reason":"Cheating"}""", "The scores of @bob in this room are cleared.", client => client.ClearScoreAsync(Token, "bob", 12, "Cheating") },
        { "mod/leaderboards/clear", """{"targetUsername":"bob","roomId":12,"statChannel":3,"reason":"Cheating"}""", "The scores of @bob in this room are cleared.", client => client.ClearScoreAsync(Token, "bob", 12, "Cheating", 3) },
        { "admin/tokens/grant", """{"amount":5000}""", "5,000 tokens were added.", client => client.GrantTokensAsync(Token, 5000) },
        { "admin/tokens/grant", """{"amount":500,"targetUsername":"bob"}""", "500 tokens were added.", client => client.GrantTokensAsync(Token, 500, "bob") },
        { "admin/items/grant", """{"itemId":"hat-1"}""", "Red Hat was added.", client => client.GrantItemAsync(Token, new StaffItem("hat-1", "Red Hat")) },
        { "admin/items/grant", """{"itemId":77,"targetUsername":"bob"}""", "Red Hat was added.", client => client.GrantItemAsync(Token, new StaffItem("77", "Red Hat", HasNumberId: true), "bob") },
        { "admin/rewards/reset-daily-cap", "{}", "The daily box cap is reset.", client => client.ResetDailyCapAsync(Token) },
        { "admin/rewards/reset-daily-cap", """{"targetUsername":"bob"}""", "The daily box cap is reset.", client => client.ResetDailyCapAsync(Token, "bob") },
        { "admin/spotlight/set", """{"activity":"golden-trophy"}""", "The spotlight is on Golden Trophy.", client => client.SetSpotlightAsync(Token, new SpotlightChoice("golden-trophy", "Golden Trophy")) },
        { "admin/leaderboards/clear-self", """{"roomId":12}""", "Your scores are cleared.", client => client.ClearOwnScoresAsync(Token, 12) },
        { "admin/leaderboards/clear-self", "{}", "Your scores are cleared.", client => client.ClearOwnScoresAsync(Token, null) },
        { "admin/players/ban", """{"targetUsername":"bob","reason":"Cheating"}""", "@bob is banned.", client => client.BanAsync(Token, "bob", "Cheating") },
        { "admin/players/unban", """{"targetUsername":"bob"}""", "@bob is no longer banned.", client => client.UnbanAsync(Token, "bob") },
        { "admin/signups/toggle", """{"paused":true}""", "Nobody can sign up now.", client => client.PauseSignUpsAsync(Token, true) },
        { "admin/signups/toggle", """{"paused":false}""", "Players can sign up again.", client => client.PauseSignUpsAsync(Token, false) }
    };

    [Theory]
    [InlineData("""{ "role": "mod", "isMod": true, "isAdmin": false, "capabilities": ["warn", "temp-ban"] }""", StaffRole.Mod, 2)]
    [InlineData("""{ "role": "admin", "isMod": true, "isAdmin": true, "accountId": 42, "username": "dev", "capabilities": ["warn"] }""", StaffRole.Admin, 1)]
    [InlineData("""{ "role": "admin", "isMod": false, "isAdmin": true, "accountId": null, "capabilities": [], "extra": {} }""", StaffRole.Admin, 0)]
    public async Task StaffAreRecognized(string json, StaffRole role, int capabilities)
    {
        _http.Json(Me, json);

        var result = await Client().CheckAsync(Token, Account);

        Assert.Equal(StaffCheck.Staff, result.Check);
        Assert.Equal(role, result.Identity!.Role);
        Assert.Equal(capabilities, result.Identity.Capabilities.Count);
    }

    [Fact]
    public async Task APlayerIsAPlayer()
    {
        _http.Json(Me, """{ "role": "player", "isMod": false, "isAdmin": false, "accountId": 42, "username": "kid", "capabilities": [] }""");

        Assert.Equal(new StaffCheckResult(StaffCheck.Player, null, default), await CheckAsync());
    }

    // Word for word what the server sends.
    [Fact]
    public async Task TheAnswersOfTheRealServerAreUnderstood()
    {
        _http.Json(Me, """{"role":"player","isMod":false,"isAdmin":false,"capabilities":[]}""");
        Assert.Equal(new StaffCheckResult(StaffCheck.Player, null, default), await CheckAsync());

        _http.Json(Me, """{"role":"mod","isMod":true,"isAdmin":false,"accountId":42,"username":"Mod_Mia","capabilities":["misc.mod-panel","mod.status"]}""");
        Assert.Equal(StaffRole.Mod, (await Client().CheckAsync(Token, Account)).Identity?.Role);

        _http.Json(Server + "lithium/admin/status", """{"onlinePlayers":0,"totalAccounts":6,"spotlight":"Soccer","signupsPaused":false,"emailConfigured":false,"activities":[{"key":"lost-skulls","title":"The Isle of Lost Skulls"}]}""");
        var status = (await Client().GetAdminStatusAsync(Token)).Value!;
        Assert.Equal((0, 6, "Soccer", false, false), (status.Online, status.Accounts, status.Spotlight, status.SignUpsPaused, status.HasEmail));
        Assert.Equal(new SpotlightChoice("lost-skulls", "The Isle of Lost Skulls"), Assert.Single(status.Activities));

        _http.Json(Server + "lithium/mod/players/search?q=target", """{"players":[{"accountId":7,"username":"Target_Tom","role":"player","isBanned":false}]}""");
        Assert.Equal(new StaffTarget("Target_Tom", 7), Assert.Single((await Client().SearchPlayersAsync(Token, "target")).Value!));

        _http.Json(Server + "lithium/admin/items/quick-list?q=hat&limit=20&offset=0", """{"items":[{"itemId":"avatar:a1,b2,,","name":"Bucket Hat"}]}""");
        Assert.Equal(new StaffItem("avatar:a1,b2,,", "Bucket Hat"), Assert.Single((await Client().GetItemsAsync(Token, "hat", 0)).Value!));
    }

    [Theory]
    [MemberData(nameof(BrokenAnswers))]
    public async Task AnAnswerThatMakesNoSenseMeansPlayer(string json)
    {
        _http.Json(Me, json);

        Assert.Equal(new StaffCheckResult(StaffCheck.Player, null, default), await CheckAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, StaffCheck.Player)]
    [InlineData(HttpStatusCode.Forbidden, StaffCheck.Player)]
    [InlineData(HttpStatusCode.NoContent, StaffCheck.Player)]
    [InlineData(HttpStatusCode.Created, StaffCheck.Player)]
    [InlineData(HttpStatusCode.Unauthorized, StaffCheck.NoAnswer)]
    [InlineData(HttpStatusCode.TooManyRequests, StaffCheck.NoAnswer)]
    [InlineData(HttpStatusCode.InternalServerError, StaffCheck.NoAnswer)]
    [InlineData(HttpStatusCode.BadGateway, StaffCheck.NoAnswer)]
    public async Task OnlyAPlainOkCanMakeSomeoneStaff(HttpStatusCode status, StaffCheck expected)
    {
        _http.Json(Me, """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [] }""", status);

        Assert.Equal(new StaffCheckResult(expected, null, default), await CheckAsync());
    }

    [Fact]
    public async Task ASlowOrMissingServerMeansNoAnswer()
    {
        Assert.Equal(StaffCheck.NoAnswer, (await CheckAsync()).Check);

        _http.Hang(Me);
        Assert.Equal(StaffCheck.NoAnswer, (await new LithiumStaffClient(_http.CreateClient(), new Uri(Server), TimeSpan.FromMilliseconds(40)).CheckAsync(Token, Account)).Check);
    }

    [Fact]
    public async Task AHugeAnswerIsNotRead()
    {
        _http.Json(Me, """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [], "filler": " """ + new string('x', LithiumStaffClient.MaxBytes) + "\" }");

        Assert.Equal(StaffCheck.NoAnswer, (await CheckAsync()).Check);
    }

    [Fact]
    public async Task LoggingOutStopsTheRequest()
    {
        _http.Hang(Me);
        using var logout = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().CheckAsync(Token, Account, logout.Token));
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task EveryActionSendsWhatTheContractSays(string path, string body, string done, Func<LithiumStaffClient, Task<StaffReply<object>>> act)
    {
        var (method, sent, login, type) = (HttpMethod.Get, "", "", "");
        _http.Respond(Server + "lithium/" + path, request =>
        {
            (method, login, type) = (request.Method, request.Headers.Authorization!.ToString(), request.Content!.Headers.ContentType!.ToString());
            sent = Read(request.Content);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{ "ok": true }""") };
        });

        var reply = await act(Client());

        Assert.True(reply.IsDone);
        Assert.Equal(done, reply.Message);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal($"Bearer {Secret}", login);
        Assert.Equal("application/json", type);
        Assert.Equal(body, sent);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task EveryActionExplainsWhatWentWrong(string path, string body, string done, Func<LithiumStaffClient, Task<StaffReply<object>>> act)
    {
        _ = (body, done);
        var address = Server + "lithium/" + path;

        _http.Json(address, """{ "error": "protected", "message": "Not\nallowed here." }""", HttpStatusCode.Forbidden);
        Assert.Equal((StaffOutcome.Forbidden, "Not allowed here."), Short(await act(Client())));

        _http.Json(address, "", HttpStatusCode.Unauthorized);
        Assert.Equal(StaffOutcome.SignedOut, (await act(Client())).Outcome);

        _http.Json(address, """{ "error": "not_found", "message": "No route for POST /lithium" }""", HttpStatusCode.NotFound);
        Assert.Equal((StaffOutcome.Refused, "This server does not have this tool."), Short(await act(Client())));

        _http.Json(address, """{ "error": "not_found", "message": "No such player." }""", HttpStatusCode.NotFound);
        Assert.Equal((StaffOutcome.Refused, "No such player."), Short(await act(Client())));

        _http.Json(address, "<html>", HttpStatusCode.BadGateway);
        Assert.Equal(StaffOutcome.Unknown, (await act(Client())).Outcome);

        _http.Hang(address);
        var silent = await act(new LithiumStaffClient(_http.CreateClient(), new Uri(Server), null, TimeSpan.FromMilliseconds(30)));
        Assert.Equal((StaffOutcome.Unknown, "No answer, so it may or may not have worked. Check before you try again."), Short(silent));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10081)]
    public async Task ATemporaryBanCannotBeLongerThanAWeek(int minutes)
    {
        var reply = await Client().TempBanAsync(Token, "bob", minutes, "Cheating");

        Assert.Equal(StaffOutcome.Refused, reply.Outcome);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    [InlineData(1_000_001)]
    public async Task ImpossibleAmountsAreNotSent(int amount)
    {
        Assert.Equal(StaffOutcome.Refused, (await Client().GrantTokensAsync(Token, amount)).Outcome);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task AProtectedRoomIsExplainedEvenWithoutAMessage(HttpStatusCode status)
    {
        _http.Json(Server + "lithium/mod/rooms/unlist", "{}", status);

        Assert.Equal("The server protects this room. Official rooms cannot be unlisted.", (await Client().UnlistRoomAsync(Token, 12, "Inappropriate room")).Message);
    }

    [Theory]
    [InlineData("""{ "onlinePlayers": 12, "totalAccounts": 431, "spotlight": "Soccer" }""")]
    [InlineData("""{ "playersOnline": 12, "accounts": 431, "spotlight": { "activity": "soccer", "title": "Soccer", "multiplier": 2 } }""")]
    [InlineData("""{ "players": { "online": 12, "registered": 431 }, "spotlight": { "name": "Soccer" } }""")]
    public async Task TheModeratorStatusIsRead(string json)
    {
        _http.Json(Server + "lithium/mod/status", json);

        var status = (await Client().GetModStatusAsync(Token)).Value!;

        Assert.Equal((12, 431, "Soccer"), (status.Online, status.Accounts, status.Spotlight));
        Assert.Null(status.SignUpsPaused);
        Assert.Null(status.HasEmail);
    }

    [Theory]
    [InlineData("""{ "onlinePlayers": 0, "totalAccounts": 1, "signupsPaused": true, "emailConfigured": false, "activities": [{ "key": "soccer", "title": "Soccer" }, { "title": "No key" }, 7] }""")]
    [InlineData("""{ "online": 0, "accounts": { "total": 1 }, "signups": { "paused": true }, "email": { "configured": false }, "activities": [{ "key": "soccer", "title": "Soccer" }] }""")]
    public async Task TheAdminStatusIsRead(string json)
    {
        _http.Json(Server + "lithium/admin/status", json);

        var status = (await Client().GetAdminStatusAsync(Token)).Value!;

        Assert.Equal((0, 1, true, false), (status.Online, status.Accounts, status.SignUpsPaused, status.HasEmail));
        Assert.Equal(new SpotlightChoice("soccer", "Soccer"), Assert.Single(status.Activities));
    }

    [Theory]
    [InlineData("""[{ "username": "bob", "accountId": 7 }, { "username": "@amy" }, { "username": "no good" }, { "displayName": "X" }, 5]""")]
    [InlineData("""{ "players": [{ "username": "bob", "id": 7 }, { "username": "amy" }] }""")]
    [InlineData("""{ "results": [{ "username": "bob", "accountId": 7 }, { "username": "amy" }] }""")]
    public async Task FoundPlayersAreRead(string json)
    {
        _http.Json(Server + "lithium/mod/players/search?q=b%26limit%3D9", json);

        var found = (await Client().SearchPlayersAsync(Token, "b&limit=9")).Value!;

        Assert.Equal(new StaffTarget[] { new("bob", 7), new("amy") }, found);
    }

    [Theory]
    [InlineData("""[{ "itemId": "hat-1", "name": "Red Hat" }, { "itemId": 77, "friendlyName": "Blue Hat" }, { "id": "plain" }, { "name": "No ID" }]""")]
    [InlineData("""{ "items": [{ "itemId": "hat-1", "name": "Red Hat" }, { "id": 77, "title": "Blue Hat" }, { "itemId": "plain" }], "total": 3 }""")]
    public async Task ItemsAreRead(string json)
    {
        _http.Json(Server + "lithium/admin/items/quick-list?q=hat&limit=20&offset=40", json);

        var items = (await Client().GetItemsAsync(Token, "hat", 40)).Value!;

        Assert.Equal(new StaffItem[] { new("hat-1", "Red Hat"), new("77", "Blue Hat", true), new("plain", "plain") }, items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("""{ "count": 3 }""")]
    public async Task AnUnknownListIsReportedAndNotGuessed(string json)
    {
        _http.Json(Server + "lithium/mod/players/search?q=bob", json);

        var reply = await Client().SearchPlayersAsync(Token, "bob");

        Assert.Equal((StaffOutcome.Unknown, "The server sent an answer this add-on does not understand."), (reply.Outcome, reply.Message));
        Assert.Null(reply.Value);
    }

    [Theory]
    [InlineData("http://play.lithium.test/")]
    [InlineData("ftp://play.lithium.test/")]
    public void OnlyHttpsIsAccepted(string address) => Assert.Throws<ArgumentException>(() => new LithiumStaffClient(_http.CreateClient(), new Uri(address)));

    [Fact]
    public async Task TheLoginNeverFollowsARedirect()
    {
        using var handler = ServerHttp.CreateHandler();
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);

        _http.Redirect(Me, "https://evil.test/lithium/staff/me");
        _http.Json("https://evil.test/lithium/staff/me", """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [] }""");

        Assert.Equal(StaffCheck.Player, (await CheckAsync()).Check);
        Assert.Equal(Me, Assert.Single(_http.Requests));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("line\r\nX-Evil: 1")]
    [InlineData("caf\u00e9")]
    public void ABrokenLoginIsNoLogin(string? value) => Assert.Null(SessionToken.Create(value));

    [Fact]
    public async Task TheLoginCannotBecomeText()
    {
        Assert.Equal("(hidden)", Token.ToString());
        Assert.Equal("(hidden)", $"{Token}");
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(Token), StringComparison.Ordinal);
        Assert.DoesNotContain("property", string.Join(' ', typeof(SessionToken).GetProperties().Select(_ => "property")), StringComparison.Ordinal);

        _http.Json(Server + "lithium/mod/players/warn", $$"""{ "message": "Bad login {{Secret}}" }""", HttpStatusCode.BadRequest);
        Assert.Equal("The server refused this (HTTP 400).", (await Client().WarnAsync(Token, Nobody.Username, "x")).Message);
    }

    private static string Read(HttpContent content)
    {
        using var copy = new MemoryStream();
        content.CopyTo(copy, null, default);
        return Encoding.UTF8.GetString(copy.ToArray());
    }

    private static (StaffOutcome, string) Short(StaffReply<object> reply) => (reply.Outcome, reply.Message);

    private LithiumStaffClient Client() => new(_http.CreateClient(), new Uri(Server));

    private async Task<StaffCheckResult> CheckAsync() => (await Client().CheckAsync(Token, Account)) with { Latency = default };
}
