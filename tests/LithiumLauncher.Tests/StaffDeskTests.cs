using System.Net;
using LithiumGameplay;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class StaffDeskTests
{
    private const string Server = "https://play.lithium.test/lithium/";
    private const string Me = Server + "staff/me";
    private const string Player = """{ "role": "player", "isMod": false, "isAdmin": false, "capabilities": [] }""";
    private const string Mod = """{ "role": "mod", "isMod": true, "isAdmin": false, "capabilities": ["x"] }""";
    private const string Admin = """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": [] }""";
    private const string AdminWithHeld = """{ "role": "admin", "isMod": true, "isAdmin": true, "capabilities": ["admin.leaderboards.quarantine"] }""";
    private const string Held = Server + "admin/leaderboards/quarantine?limit=1";
    private const string Status = """{ "onlinePlayers": 3, "totalAccounts": 1200, "spotlight": "Soccer", "signupsPaused": false, "emailConfigured": false }""";

    private readonly StubHttpHandler _http = new();
    private readonly FakeWorld _world = new();
    private readonly StaffDesk _desk;
    private TimeSpan _now = TimeSpan.FromMinutes(1);

    public StaffDeskTests()
    {
        _http.Json(Server + "mod/status", Status);
        _http.Json(Server + "admin/status", Status);
        _desk = new StaffDesk(new LithiumStaffClient(_http.CreateClient(), new Uri(Server), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)), _world, () => _now);
    }

    public static TheoryData<string, HttpStatusCode> NotStaff => new()
    {
        { Player, HttpStatusCode.OK }, { "{", HttpStatusCode.OK }, { "", HttpStatusCode.OK },
        { "", HttpStatusCode.NotFound }, { "", HttpStatusCode.Unauthorized }, { Admin, HttpStatusCode.Forbidden }, { Admin, HttpStatusCode.BadGateway }
    };

    [Fact]
    public void EverybodyStartsAsAPlayer()
    {
        var state = new StaffSessionState();

        Assert.Equal(StaffRole.Player, state.Role);
        Assert.Empty(state.Capabilities);
        Assert.False(state.IsModPanelExpanded);
        Assert.False(state.IsAdminPanelExpanded);
    }

    [Fact]
    public void ThePanelsOpenOnlyForTheirRole()
    {
        var state = new StaffSessionState();
        state.ToggleModPanel();
        state.ToggleAdminPanel();
        Assert.False(state.IsModPanelExpanded || state.IsAdminPanelExpanded);

        state.Accept(new StaffIdentity(StaffRole.Mod, null, null, new HashSet<string>()));
        state.ToggleModPanel();
        state.ToggleAdminPanel();
        Assert.True(state.IsModPanelExpanded);
        Assert.False(state.IsAdminPanelExpanded);

        state.Accept(new StaffIdentity(StaffRole.Admin, null, null, new HashSet<string>()));
        state.ToggleAdminPanel();
        Assert.True(state.IsModPanelExpanded && state.IsAdminPanelExpanded);

        state.Accept(new StaffIdentity(StaffRole.Mod, null, null, new HashSet<string>()));
        Assert.True(state.IsModPanelExpanded);
        Assert.False(state.IsAdminPanelExpanded);

        state.Accept(new StaffIdentity(StaffRole.Player, null, null, new HashSet<string> { "x" }));
        Assert.Empty(state.Capabilities);
        Assert.False(state.IsModPanelExpanded);
    }

    [Theory]
    [MemberData(nameof(NotStaff))]
    public async Task WhoeverIsNotStaffGetsNothing(string json, HttpStatusCode status)
    {
        _http.Json(Me, json, status);
        await LogInAsync(1);
        var version = _desk.Version;

        _desk.ToggleModPanel();
        _desk.ToggleAdminPanel();
        _desk.Warn();
        _desk.GiveTokens(500);
        _desk.SwitchDiagnostics();

        Assert.Empty(StaffPanels.Build(_desk));
        Assert.Empty(_desk.DescribeDiagnostics());
        Assert.False(_desk.State.IsModPanelExpanded || _desk.State.IsAdminPanelExpanded || _desk.HasDiagnostics);
        Assert.Equal(0, version);
        Assert.Equal(Me, Assert.Single(_http.Requests));
    }

    [Theory]
    [InlineData(Player, HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.NotFound)]
    public async Task APlayerIsAskedAboutOnlyOncePerLogin(string json, HttpStatusCode status)
    {
        _http.Json(Me, json, status);
        await LogInAsync(1);

        for (var hour = 0; hour < 5; hour++)
        {
            Pass(TimeSpan.FromHours(1));
        }

        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task ASilentServerIsAskedLessAndLessOften()
    {
        _http.Json(Me, "", HttpStatusCode.BadGateway);
        await LogInAsync(1);

        foreach (var minutes in new[] { 1, 2, 4, 8, 15, 15 })
        {
            var asked = _http.Requests.Count;
            Pass(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
            Assert.Equal(asked, _http.Requests.Count);
            Pass(TimeSpan.FromSeconds(1));
            await UntilAsync(() => _http.Requests.Count == asked + 1 && !_desk.IsChecking);
        }

        _http.Json(Me, Mod);
        Pass(StaffDesk.LongestRetry);
        await UntilAsync(() => _desk.State.Role == StaffRole.Mod);
    }

    [Fact]
    public void NothingIsSentBeforeTheLogin()
    {
        for (var second = 0; second < 90; second++)
        {
            Pass(TimeSpan.FromSeconds(1));
        }

        _world.AccountId = 7;
        _world.Token = null;
        for (var second = 0; second < 90; second++)
        {
            Pass(TimeSpan.FromSeconds(1));
        }

        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(8)]
    public async Task ALogoutOrAnotherAccountEndsEverythingAtOnce(int next)
    {
        await BecomeAsync(Admin);
        _desk.ToggleModPanel();
        _desk.ToggleAdminPanel();
        _desk.SwitchDiagnostics();
        _desk.Targets.Add(new[] { new StaffTarget("bob") });
        _http.Hang(Me);

        _world.AccountId = next;
        _desk.Tick();

        Assert.Equal(StaffRole.Player, _desk.State.Role);
        Assert.Empty(StaffPanels.Build(_desk));
        Assert.Empty(_desk.DescribeDiagnostics());
        Assert.Null(_desk.Targets.Chosen);
        Assert.False(_desk.HasDiagnostics || _desk.IsBusy || _desk.State.IsModPanelExpanded || _desk.State.IsAdminPanelExpanded);
        Assert.All(Enum.GetValues<StaffArea>(), area => Assert.Equal("", _desk.MessageOf(area)));
    }

    [Fact]
    public async Task TheAnswerForTheOldAccountDoesNotHelpTheNewOne()
    {
        using var release = new ManualResetEventSlim();
        _http.Respond(Me, _ =>
        {
            release.Wait(TimeSpan.FromSeconds(5));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Admin) };
        });
        _world.LogIn(1);
        _desk.Tick();
        await UntilAsync(() => _http.Requests.Count == 1);

        _http.Json(Me, Player);
        _world.LogIn(2);
        release.Set();
        await UntilAsync(() => _http.Requests.Count == 2 && !_desk.IsChecking);
        await Task.Delay(50);
        _desk.Tick();

        Assert.Equal(StaffRole.Player, _desk.State.Role);
        Assert.Equal(0, _desk.State.AccessVersion);
    }

    [Fact]
    public async Task ALostRoleIsNoticed()
    {
        await BecomeAsync(Admin);
        _desk.ToggleAdminPanel();
        _http.Json(Me, Mod);

        Pass(StaffDesk.CheckInterval);
        await UntilAsync(() => _desk.State.Role == StaffRole.Mod);
        Assert.Equal(LithiumFeatureRegistry.ModPanel, Assert.Single(StaffPanels.Build(_desk)).Feature);

        _http.Json(Me, "", HttpStatusCode.InternalServerError);
        Pass(StaffDesk.CheckInterval);
        await UntilAsync(() => _desk.State.Role == StaffRole.Player);
        Assert.Empty(StaffPanels.Build(_desk));
    }

    [Fact]
    public async Task AnInvalidLoginDuringAnActionEndsTheStaffSession()
    {
        await BecomeAsync(Admin);
        _http.Json(Server + "admin/tokens/grant", "", HttpStatusCode.Unauthorized);
        _http.Json(Me, "", HttpStatusCode.Unauthorized);

        _desk.GiveTokens(500);

        await UntilAsync(() => _desk.State.Role == StaffRole.Player);
    }

    [Fact]
    public async Task ARefusedActionChecksTheRoleAgain()
    {
        await BecomeAsync(Mod);
        _desk.Targets.Add(new[] { new StaffTarget("bob") });
        _http.Json(Server + "mod/players/warn", """{ "message": "Not for you." }""", HttpStatusCode.Forbidden);
        _http.Json(Me, Player);

        PressTwice(_desk.Warn);

        await UntilAsync(() => _desk.State.Role == StaffRole.Player);
        Assert.Empty(StaffPanels.Build(_desk));
    }

    [Fact]
    public async Task ConsequencesNeedTwoPresses()
    {
        await BecomeAsync(Admin);
        _world.Room = new CurrentRoom(12, "Cool Room");
        _desk.Targets.Add(new[] { new StaffTarget("bob") });
        _desk.RefreshAdminStatus();
        await UntilAsync(() => !_desk.IsBusy);
        var actions = new (string Path, StaffArea Area, Action Press, string Asks)[]
        {
            ("mod/players/warn", StaffArea.ModPlayer, _desk.Warn, "warn @bob"),
            ("mod/players/temp-ban", StaffArea.ModPlayer, _desk.TempBan, "ban @bob for 15 minutes"),
            ("mod/rooms/unlist", StaffArea.ModRoom, _desk.Unlist, "hide Cool Room (room 12)"),
            ("mod/leaderboards/clear", StaffArea.ModRoom, _desk.ClearPlayerScore, "delete the scores of @bob in Cool Room (room 12)"),
            ("admin/players/ban", StaffArea.AdminBan, _desk.Ban, "ban @bob forever"),
            ("admin/players/unban", StaffArea.AdminBan, _desk.Unban, "lift the ban of @bob"),
            ("admin/signups/toggle", StaffArea.AdminSignUps, _desk.SwitchSignUps, "stop all new sign-ups"),
            ("admin/spotlight/set", StaffArea.AdminRewards, _desk.ApplySpotlight, "put the spotlight on Crescendo for everyone"),
            ("admin/leaderboards/clear-self", StaffArea.AdminRewards, _desk.ClearMyScores, "delete your own scores in Cool Room (room 12)")
        };

        foreach (var (path, area, press, asks) in actions)
        {
            _http.Json(Server + path, """{ "ok": true, "message": "All good." }""");
            var sent = _http.Requests.Count;

            press();
            Assert.StartsWith($"Press again within 5 seconds to {asks}", _desk.MessageOf(area), StringComparison.Ordinal);
            Pass(ConfirmGuard.Window + TimeSpan.FromMilliseconds(1));
            Assert.Equal("", _desk.MessageOf(area));
            press();
            press();
            Assert.Equal(sent, _http.Requests.Count);

            Pass(TimeSpan.FromSeconds(1));
            press();
            await UntilAsync(() => _desk.MessageOf(area) == "All good.");
            await UntilAsync(() => !_desk.IsBusy);
            Assert.Single(_http.Requests, request => request == Server + path);
        }
    }

    [Fact]
    public async Task ASecondPressForSomethingElseIsNotAConfirmation()
    {
        await BecomeAsync(Mod);
        _desk.Targets.Add(new[] { new StaffTarget("bob"), new StaffTarget("amy") });
        var sent = _http.Requests.Count;
        var changes = new Action[]
        {
            () => _desk.MovePlayer(1), () => _desk.MoveReason(1), () => _desk.Choose(BanLength.Choices[3]),
            () => _desk.Targets.Move(1)
        };

        foreach (var change in changes)
        {
            _desk.TempBan();
            change();
            Pass(TimeSpan.FromSeconds(1));
            _desk.TempBan();
            Pass(TimeSpan.FromSeconds(6));
        }

        _world.Room = new CurrentRoom(12, "Same Name");
        _desk.Unlist();
        _world.Room = new CurrentRoom(13, "Same Name");
        Pass(TimeSpan.FromSeconds(1));
        _desk.Unlist();
        Assert.Equal(sent, _http.Requests.Count);

        _desk.TempBan();
        Assert.Equal("", _desk.MessageOf(StaffArea.ModRoom));
    }

    [Fact]
    public async Task OneRequestPerAreaAtATime()
    {
        await BecomeAsync(Admin);
        _http.Hang(Server + "admin/tokens/grant");
        var sent = _http.Requests.Count;

        _desk.GiveTokens(500);
        _desk.GiveTokens(5000);
        _desk.GiveTokens(500);
        await UntilAsync(() => _http.Requests.Count > sent);

        Assert.True(_desk.IsBusy);
        Assert.Equal("Working...", _desk.MessageOf(StaffArea.AdminEconomy));
        Assert.Equal(sent + 1, _http.Requests.Count);
    }

    [Fact]
    public async Task OpeningThePanelLoadsTheStatusAndThePlayersHere()
    {
        await BecomeAsync(Admin);
        _world.Players = new[] { new StaffTarget("bob", 2), new StaffTarget("amy", 3) };

        _desk.ToggleAdminPanel();
        _desk.ToggleModPanel();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal("3 online, 1,200 accounts, spotlight: Soccer", _desk.MessageOf(StaffArea.ModServer));
        Assert.Equal("3 online, 1,200 accounts, spotlight: Soccer, sign-ups open, email off", _desk.MessageOf(StaffArea.AdminServer));
        Assert.Equal("2 other players are here.", _desk.MessageOf(StaffArea.ModPlayer));
        Assert.Equal("bob", _desk.Targets.Chosen!.Username);
        Assert.Equal(2, _desk.Targets.Count);
    }

    [Fact]
    public async Task ThePanelWorksWhenThePlayersHereCannotBeRead()
    {
        await BecomeAsync(Mod);
        _world.Players = null;

        _desk.ToggleModPanel();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal("The add-on could not read who is in this room. Use the search.", _desk.MessageOf(StaffArea.ModPlayer));
        Assert.StartsWith("3 online", _desk.MessageOf(StaffArea.ModServer), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignUpsCanBeSwitchedOnlyWhenTheirStateIsKnown()
    {
        await BecomeAsync(Admin);
        var sent = _http.Requests.Count;
        PressTwice(_desk.SwitchSignUps);
        Assert.Equal(sent, _http.Requests.Count);
        Assert.Contains("Refresh the server status first", _desk.MessageOf(StaffArea.AdminSignUps), StringComparison.Ordinal);

        _desk.RefreshAdminStatus();
        await UntilAsync(() => !_desk.IsBusy);
        Assert.False(_desk.AreSignUpsPaused);
        _http.Json(Server + "admin/signups/toggle", "{}");
        _http.Json(Server + "admin/status", """{ "signupsPaused": true }""");
        PressTwice(_desk.SwitchSignUps);
        await UntilAsync(() => _desk.AreSignUpsPaused == true && !_desk.IsBusy);
        Assert.Contains("sign-ups PAUSED", _desk.MessageOf(StaffArea.AdminServer), StringComparison.Ordinal);
        Assert.Equal("Nobody can sign up now.", _desk.MessageOf(StaffArea.AdminSignUps));
    }

    [Fact]
    public async Task ASilentAnswerAboutSignUpsIsCheckedAndNotGuessed()
    {
        await BecomeAsync(Admin);
        _desk.RefreshAdminStatus();
        await UntilAsync(() => !_desk.IsBusy);
        _http.Json(Server + "admin/signups/toggle", "", HttpStatusCode.GatewayTimeout);
        _http.Json(Server + "admin/status", """{ "signupsPaused": true }""");

        PressTwice(_desk.SwitchSignUps);
        await UntilAsync(() => _desk.AreSignUpsPaused == true && !_desk.IsBusy);

        _desk.SwitchSignUps();
        Assert.Contains("let players sign up again", _desk.MessageOf(StaffArea.AdminSignUps), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewSpotlightShowsInBothPanels()
    {
        await BecomeAsync(Admin);
        _desk.ToggleModPanel();
        _desk.ToggleAdminPanel();
        await UntilAsync(() => !_desk.IsBusy);
        foreach (var path in new[] { "mod/status", "admin/status" })
        {
            _http.Json(Server + path, """{ "spotlight": "Crescendo" }""");
        }

        _http.Json(Server + "admin/spotlight/set", "{}");
        PressTwice(_desk.ApplySpotlight);

        await UntilAsync(() => new[] { StaffArea.ModServer, StaffArea.AdminServer }.All(area => _desk.MessageOf(area).Contains("spotlight: Crescendo", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("", HttpStatusCode.NotFound)]
    [InlineData("<html>", HttpStatusCode.OK)]
    public async Task StaffComeBackAfterTheServerRestarted(string json, HttpStatusCode status)
    {
        await BecomeAsync(Admin);
        _http.Json(Me, json, status);
        Pass(StaffDesk.CheckInterval);
        await UntilAsync(() => _desk.State.Role == StaffRole.Player && !_desk.IsChecking);
        Assert.Empty(StaffPanels.Build(_desk));

        var asked = _http.Requests.Count;
        Pass(StaffDesk.FirstRetry);
        await UntilAsync(() => _http.Requests.Count == asked + 1 && !_desk.IsChecking);

        _http.Json(Me, Admin);
        Pass(StaffDesk.FirstRetry * 2);
        await UntilAsync(() => _desk.State.Role == StaffRole.Admin);

        _http.Json(Me, Player);
        _world.LogIn(2);
        _desk.Tick();
        await UntilAsync(() => _desk.State.Role == StaffRole.Player && !_desk.IsChecking);
        asked = _http.Requests.Count;
        Pass(TimeSpan.FromHours(1));
        Assert.Equal(asked, _http.Requests.Count);
    }

    [Fact]
    public async Task AnEarlierItemPageThatIsEmptyNowDoesNotBreakThePanel()
    {
        await BecomeAsync(Admin);
        ItemPage(0, Enumerable.Range(0, 20));
        ItemPage(20, Enumerable.Range(20, 3));
        for (var i = 0; i <= 20; i++)
        {
            await MoveAsync(_desk.NextItem);
        }

        Assert.Equal("Item 20", _desk.Item!.Name);
        ItemPage(0, Array.Empty<int>());
        await MoveAsync(_desk.PreviousItem);

        Assert.Null(_desk.Item);
        Assert.Contains("No item chosen", TextsOf(StaffPanels.Build(_desk)[1]));
    }

    [Fact]
    public async Task FoundPlayersComeFirstAndStayInTheList()
    {
        await BecomeAsync(Mod);
        _world.Players = new[] { new StaffTarget("bob"), new StaffTarget("amy") };
        _desk.FindPlayersHere(StaffArea.ModPlayer);
        _http.Json(Server + "mod/players/search?q=Zed", """{ "players": [{ "username": "Zed" }, { "username": "BOB" }] }""");

        _desk.Search(StaffArea.ModPlayer, " @Zed ");
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal("2 players found.", _desk.MessageOf(StaffArea.ModPlayer));
        Assert.Equal(("Zed", 3), (_desk.Targets.Chosen!.Username, _desk.Targets.Count));
        _desk.MovePlayer(-1);
        Assert.Equal("amy", _desk.Targets.Chosen!.Username);

        _desk.Search(StaffArea.ModPlayer, "two words");
        Assert.Equal("Type a username without spaces.", _desk.MessageOf(StaffArea.ModPlayer));
        _http.Json(Server + "mod/players/search?q=nobody", "[]");
        _desk.Search(StaffArea.ModPlayer, "nobody");
        await UntilAsync(() => !_desk.IsBusy);
        Assert.Equal(("No player has a name like that.", 3), (_desk.MessageOf(StaffArea.ModPlayer), _desk.Targets.Count));
    }

    [Fact]
    public async Task ItemsAreBrowsedPageByPage()
    {
        await BecomeAsync(Admin);
        ItemPage(0, Enumerable.Range(0, 20));
        ItemPage(20, Enumerable.Range(20, 3));
        PressTwice(_desk.GiveItem);
        Assert.Equal("Choose an item first.", _desk.MessageOf(StaffArea.AdminEconomy));

        await MoveAsync(_desk.NextItem);
        Assert.Equal("Item 0", _desk.Item!.Name);
        await MoveAsync(_desk.PreviousItem);
        Assert.Equal("This is the first item.", _desk.MessageOf(StaffArea.AdminEconomy));
        for (var i = 1; i <= 22; i++)
        {
            await MoveAsync(_desk.NextItem);
            Assert.Equal($"Item {i}", _desk.Item!.Name);
        }

        await MoveAsync(_desk.NextItem);
        Assert.Equal("Item 0", _desk.Item!.Name);

        for (var i = 1; i <= 20; i++)
        {
            await MoveAsync(_desk.NextItem);
        }

        await MoveAsync(_desk.PreviousItem);
        Assert.Equal("Item 19", _desk.Item!.Name);

        _http.Json(Server + "admin/items/grant", "{}");
        _desk.GiveItem();
        await UntilAsync(() => !_desk.IsBusy);
        Assert.Equal("Item 19 was added.", _desk.MessageOf(StaffArea.AdminEconomy));
    }

    [Fact]
    public async Task TheActivitiesOfTheServerReplaceTheBuiltInOnes()
    {
        await BecomeAsync(Admin);
        _desk.MoveActivity(-1);
        Assert.Equal("charades", _desk.Activity.Key);
        _http.Json(Server + "admin/status", """{ "activities": [{ "key": "new-one", "title": "New One" }, { "key": "charades", "title": "Charades" }] }""");

        _desk.RefreshAdminStatus();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Equal("charades", _desk.Activity.Key);
        _desk.MoveActivity(1);
        Assert.Equal("New One", _desk.Activity.Title);
    }

    [Fact]
    public async Task DiagnosticsShowTheSceneTheRoomTheRoleAndTheDelay()
    {
        await BecomeAsync(Admin);
        _world.Room = new CurrentRoom(12, "Cool Room");

        _desk.SwitchDiagnostics();
        var lines = _desk.DescribeDiagnostics();

        Assert.Equal(new[] { "Scene: TestScene", "Room: Cool Room (12)", "Role: Admin" }, lines.Take(3));
        Assert.Matches("^Server: [0-9]+ ms, checked 0 s ago$", lines[3]);
        _desk.SwitchDiagnostics();
        Assert.Empty(_desk.DescribeDiagnostics());
    }

    [Theory]
    [InlineData(Mod)]
    [InlineData(Admin)]
    public async Task AStaffSessionNeverShowsTheLogin(string role)
    {
        await BecomeAsync(role);
        foreach (var panel in StaffPanels.Build(_desk))
        {
            panel.Toggle();
        }

        await UntilAsync(() => !_desk.IsBusy);
        var texts = StaffPanels.Build(_desk).SelectMany(panel => panel.Cards).SelectMany(card => card.Rows.SelectMany(row => row.Controls).Select(control => control.Text()).Append(card.Message()).Append(card.Title));

        Assert.All(texts.Concat(_desk.DescribeDiagnostics()), text => Assert.DoesNotContain(StaffClientTests.Secret, text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ModeratorsSeeOnlyTheModerationPanel()
    {
        await BecomeAsync(Mod);

        var panel = Assert.Single(StaffPanels.Build(_desk));

        Assert.Equal("Lithium Moderation Panel", panel.Title);
        Assert.Equal(new[] { "Live Server", "Player", "Room & Leaderboard" }, panel.Cards.Select(card => card.Title));
        Assert.Equal(new[]
        {
            "Refresh", "Previous", "No player chosen", "Next", "Search by username", "In This Room", "Previous", "Disruptive behavior", "Next",
            "15m", "1h", "24h", "7d", "Warn Player", "Temp Ban 15m", "Current room unknown", "Unlist Current Custom Room", "Clear Cheated Leaderboard Entry"
        }, TextsOf(panel));
        Assert.False(panel.IsExpanded());
    }

    [Fact]
    public async Task AdminsSeeBothPanelsAndBothStartClosed()
    {
        await BecomeAsync(Admin);

        var panels = StaffPanels.Build(_desk);

        Assert.Equal(new[] { "Lithium Moderation Panel", "Lithium Admin / Dev Panel" }, panels.Select(panel => panel.Title));
        Assert.All(panels, panel => Assert.False(panel.IsExpanded()));
        Assert.Equal(new[]
        {
            "Refresh", "+500 Tokens", "+5,000 Tokens", "Search items", "Previous", "No item chosen", "Next", "Grant Item", "Reset My Daily Box Cap",
            "Previous", "Crescendo", "Next", "Apply Spotlight", "Clear My Test Leaderboards",
            "Previous", "No player chosen", "Next", "Search by username", "In This Room", "Previous", "Disruptive behavior", "Next", "Perm Ban", "Unban",
            "Pause / Resume Public Sign-Ups", "Dev Diagnostics Overlay: Off"
        }, TextsOf(panels[1]));
    }

    [Fact]
    public async Task OnlyAStatusIsShownAboveTheButtons()
    {
        await BecomeAsync(Admin);

        var cards = StaffPanels.Build(_desk).SelectMany(panel => panel.Cards);

        Assert.Equal(new[] { "Live Server", "Server Status" }, cards.Where(card => card.IsStatus).Select(card => card.Title));
    }

    [Fact]
    public async Task OpeningAndClosingIsRepeatable()
    {
        await BecomeAsync(Admin);
        var before = StaffPanels.Build(_desk).Select(TextsOf).Select(texts => texts.Length).ToArray();

        for (var i = 0; i < 7; i++)
        {
            foreach (var panel in StaffPanels.Build(_desk))
            {
                panel.Toggle();
                await UntilAsync(() => !_desk.IsBusy);
                Assert.Equal(i % 2 == 0, panel.IsExpanded());
            }

            Assert.Equal(before, StaffPanels.Build(_desk).Select(TextsOf).Select(texts => texts.Length));
        }

        Assert.Equal(1, _desk.State.AccessVersion);
    }

    [Fact]
    public async Task AMissingCapabilityHidesJustThatTool()
    {
        var registry = new LithiumFeatureRegistry();
        foreach (var feature in LithiumFeatureRegistry.Standard.Features)
        {
            registry.Register(feature.Id, feature.Audience, feature.Id == LithiumFeatureRegistry.TempBanPlayer ? "temp-ban" : null);
        }

        var desk = new StaffDesk(new LithiumStaffClient(_http.CreateClient(), new Uri(Server)), _world, () => _now, registry);
        _http.Json(Me, Mod);
        _world.LogIn(1);
        desk.Tick();
        await UntilAsync(() => desk.State.Role == StaffRole.Mod, desk);

        var texts = TextsOf(Assert.Single(StaffPanels.Build(desk)));

        Assert.Contains("Warn Player", texts);
        Assert.DoesNotContain("15m", texts);
        Assert.DoesNotContain("Temp Ban 15m", texts);
        desk.Targets.Add(new[] { new StaffTarget("bob") });
        desk.TempBan();
        Assert.False(desk.IsWaitingFor(LithiumFeatureRegistry.TempBanPlayer));
    }

    [Theory]
    [InlineData(0, "Nothing to check.")]
    [InlineData(4, "Open Quarantine on the admin website to decide.")]
    public async Task AdminsSeeHowManyScoresAreHeld(int total, string message)
    {
        _http.Json(Held, $$"""{"total":{{total}},"items":[]}""");
        await BecomeAsync(AdminWithHeld);
        var panel = StaffPanels.Build(_desk)[1];
        Assert.Contains("Quarantined Scores: ?", TextsOf(panel));

        panel.Toggle();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Contains($"Quarantined Scores: {total}", TextsOf(panel));
        Assert.Equal(message, panel.Cards.Single(card => card.Title == "Leaderboard Checks").Message());
        Assert.DoesNotContain(TextsOf(StaffPanels.Build(_desk)[0]), text => text.Contains("Quarantined", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Player)]
    [InlineData(Mod)]
    [InlineData(Admin)]
    public async Task NobodyElseAsksForTheHeldScores(string role)
    {
        _http.Json(Held, """{"total":4,"items":[]}""");
        _http.Json(Me, role);
        await LogInAsync(1);

        _desk.ToggleModPanel();
        _desk.ToggleAdminPanel();
        _desk.RefreshHeldScores();
        await UntilAsync(() => !_desk.IsBusy);

        Assert.Null(_desk.HeldScores);
        Assert.DoesNotContain(Held, _http.Requests);
        Assert.DoesNotContain(StaffPanels.Build(_desk).SelectMany(TextsOf), text => text.Contains("Quarantined", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheHeldScoresAreForgottenWithTheLogin()
    {
        _http.Json(Held, """{"total":4,"items":[]}""");
        await BecomeAsync(AdminWithHeld);
        _desk.ToggleAdminPanel();
        await UntilAsync(() => !_desk.IsBusy);
        Assert.Equal(4, _desk.HeldScores);

        _world.AccountId = -1;
        _desk.Tick();

        Assert.Null(_desk.HeldScores);
    }

    [Fact]
    public async Task AWaitingButtonSaysSo()
    {
        await BecomeAsync(Mod);
        _desk.Targets.Add(new[] { new StaffTarget("bob") });
        var panel = Assert.Single(StaffPanels.Build(_desk));

        _desk.TempBan();
        Assert.Contains(StaffPanels.PressAgain, TextsOf(panel));
        Assert.Contains("Warn Player", TextsOf(panel));
        Assert.Contains("@bob (1/1)", TextsOf(panel));

        Pass(ConfirmGuard.Window + TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(StaffPanels.PressAgain, TextsOf(panel));
    }

    private static string[] TextsOf(StaffPanel panel) => panel.Cards.SelectMany(card => card.Rows).SelectMany(row => row.Controls).Select(control => control.Text()).ToArray();

    private void ItemPage(int offset, IEnumerable<int> numbers) => _http.Json(Server + $"admin/items/quick-list?q=&limit=20&offset={offset}",
        $$"""{ "items": [{{string.Join(',', numbers.Select(number => $$"""{ "itemId": "{{number}}", "name": "Item {{number}}" }"""))}}] }""");

    private async Task MoveAsync(Action move)
    {
        move();
        await UntilAsync(() => !_desk.IsBusy);
    }

    private void PressTwice(Action press)
    {
        press();
        Pass(TimeSpan.FromSeconds(1));
        press();
    }

    private void Pass(TimeSpan time)
    {
        _now += time;
        _desk.Tick();
    }

    private async Task LogInAsync(int account)
    {
        _world.LogIn(account);
        _desk.Tick();
        await UntilAsync(() => _http.Requests.Count > 0 && !_desk.IsChecking);
    }

    private async Task BecomeAsync(string role)
    {
        _http.Json(Me, role);
        await LogInAsync(1);
        Assert.NotEqual(StaffRole.Player, _desk.State.Role);
    }

    private async Task UntilAsync(Func<bool> condition, StaffDesk? desk = null)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(5);
            (desk ?? _desk).Tick();
        }

        Assert.True(condition());
    }

    private sealed class FakeWorld : IStaffWorld
    {
        public int AccountId { get; set; } = -1;

        public string Scene => "TestScene";

        public CurrentRoom? Room { get; set; }

        public SessionToken? Token { get; set; }

        public IReadOnlyList<StaffTarget>? Players { get; set; } = Array.Empty<StaffTarget>();

        public void LogIn(int account) => (AccountId, Token) = (account, SessionToken.Create(StaffClientTests.Secret));

        public SessionToken? ReadToken() => Token;

        public IReadOnlyList<StaffTarget> FindPlayersHere() => Players ?? throw new InvalidOperationException();
    }
}
