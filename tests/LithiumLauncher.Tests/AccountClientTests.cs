using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core.Accounts;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class AccountClientTests
{
    public const string Password = "correct horse 7";

    private const string Server = "https://play.lithium.test";
    private const string RegisterUrl = $"{Server}/launcher/register";

    public static readonly string[] Codes = [.. Enumerable.Range(0, 8).Select(index => $"AB{index}DE-FGHJK-MNPQR-STVW{index}")];

    private readonly StubHttpHandler _http = new();

    public static string CreatedJson(string username = "New_Player-1") => JsonSerializer.Serialize(new { username, recoveryCodes = Codes });

    [Fact]
    public async Task SignUpSendsTheHeaderAndOnlyTheNameAndPassword()
    {
        HttpMethod? method = null;
        string? client = null;
        string? type = null;
        string? body = null;
        _http.Respond(RegisterUrl, request =>
        {
            method = request.Method;
            client = Assert.Single(request.Headers.GetValues("X-Lithium-Client"));
            type = request.Content!.Headers.ContentType!.ToString();
            body = Encoding.UTF8.GetString(request.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult());
            return Answer(HttpStatusCode.Created, CreatedJson());
        });

        var result = await CreateAsync(" New_Player-1 ", "pass \"wörd\" 🎉");

        Assert.Equal(AccountOutcome.Created, result.Outcome);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("launcher", client);
        Assert.Equal("application/json", type);
        using var json = JsonDocument.Parse(body!);
        Assert.Equal(["username", "password"], json.RootElement.EnumerateObject().Select(item => item.Name));
        Assert.Equal("New_Player-1", json.RootElement.GetProperty("username").GetString());
        Assert.Equal("pass \"wörd\" 🎉", json.RootElement.GetProperty("password").GetString());
        Assert.Equal([RegisterUrl], _http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.OK)]
    public async Task NewAccountHasItsNameAndAllCodes(HttpStatusCode status)
    {
        _http.Json(RegisterUrl, CreatedJson("newplayer"), status);

        var result = await CreateAsync("NewPlayer");

        Assert.Equal(AccountOutcome.Created, result.Outcome);
        Assert.Equal("newplayer", result.Account!.Username);
        Assert.Equal(Codes, result.Account.RecoveryCodes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>ok</html>")]
    [InlineData("[]")]
    [InlineData("""{"username":"New_Player-1"}""")]
    [InlineData("""{"username":"New_Player-1","recoveryCodes":[]}""")]
    [InlineData("""{"username":"New_Player-1","recoveryCodes":[1,2]}""")]
    [InlineData("""{"username":"New_Player-1","recoveryCodes":["AAAAA-BBBBB","<script>alert(1)</script>"]}""")]
    public async Task AccountWithUnreadableCodesIsNotCalledAFailure(string json)
    {
        _http.Json(RegisterUrl, json, HttpStatusCode.Created);

        var result = await CreateAsync();

        Assert.Equal(AccountOutcome.Unclear, result.Outcome);
        Assert.Null(result.Account);
        Assert.Contains("account was made", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_request","message":"That name is reserved."}""", AccountOutcome.Refused, "That name is reserved.")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_request","error_description":"Use at least 8 characters."}""", AccountOutcome.Refused, "Use at least 8 characters.")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"Bad\u202E name\nhere"}""", AccountOutcome.Refused, "Bad name here")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":"invite_only","message":"Sign-ups need an invite right now."}""", AccountOutcome.Refused, "Sign-ups need an invite right now.")]
    [InlineData(HttpStatusCode.Conflict, """{"error":"username_taken","message":"That username is taken."}""", AccountOutcome.BadUsername, "That username is taken.")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":"rate_limited","message":"Too many sign-ups today."}""", AccountOutcome.TooManyTries, "Too many sign-ups today.")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":"closed","message":"Sign-ups are closed for now."}""", AccountOutcome.Refused, "Sign-ups are closed for now.")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"That username is reserved.","field":"username"}""", AccountOutcome.BadUsername, "That username is reserved.")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"Use at least 8 characters.","field":"password"}""", AccountOutcome.BadPassword, "Use at least 8 characters.")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"That request is too large.","field":"request"}""", AccountOutcome.Refused, "That request is too large.")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"That is not right.","field":7}""", AccountOutcome.Refused, "That is not right.")]
    [InlineData(HttpStatusCode.Conflict, """{"error":"That username is already taken.","field":"username"}""", AccountOutcome.BadUsername, "That username is already taken.")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":"Account creation is temporarily paused."}""", AccountOutcome.Refused, "Account creation is temporarily paused.")]
    public async Task ServerExplainsWhatWentWrong(HttpStatusCode status, string json, AccountOutcome outcome, string message)
    {
        _http.Json(RegisterUrl, json, status);

        var result = await CreateAsync();

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(message, result.Message);
        Assert.Null(result.Account);
        Assert.Null(result.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, AccountOutcome.Refused)]
    [InlineData(HttpStatusCode.Conflict, AccountOutcome.BadUsername)]
    [InlineData(HttpStatusCode.TooManyRequests, AccountOutcome.TooManyTries)]
    [InlineData(HttpStatusCode.ServiceUnavailable, AccountOutcome.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, AccountOutcome.Unclear)]
    [InlineData(HttpStatusCode.BadGateway, AccountOutcome.Unclear)]
    public async Task ErrorWithoutAnExplanationStillHasAMessage(HttpStatusCode status, AccountOutcome outcome)
    {
        foreach (var body in new[] { "", "<html>oops</html>", """{"error":"internal_error"}""", "[]", """{"message":5}""" })
        {
            _http.Json(RegisterUrl, body, status);

            var result = await CreateAsync();

            Assert.Equal(outcome, result.Outcome);
            Assert.Contains(' ', result.Message);
            Assert.DoesNotContain("internal_error", result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("<html>", result.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, 90, 90)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 30, 30)]
    [InlineData(HttpStatusCode.TooManyRequests, 999999999, 86400)]
    [InlineData(HttpStatusCode.TooManyRequests, 0, null)]
    public async Task ServerSaysHowLongToWait(HttpStatusCode status, int seconds, int? expected)
    {
        _http.Respond(RegisterUrl, _ =>
        {
            var answer = Answer(status, """{"message":"Please wait."}""");
            answer.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
            return answer;
        });

        var result = await CreateAsync();

        Assert.Equal(expected, result.RetryAfter?.TotalSeconds);
    }

    [Theory]
    [InlineData("600", 600)]
    [InlineData("86400", 86400)]
    [InlineData("9999999", 86400)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("\"600\"", null)]
    [InlineData("1e99", null)]
    public async Task WaitIsAlsoReadFromTheAnswer(string seconds, int? expected)
    {
        _http.Json(RegisterUrl, $$"""{"error":"Too many sign-up attempts. Please wait and try again.","retryAfterSeconds":{{seconds}}}""", HttpStatusCode.TooManyRequests);

        var result = await CreateAsync();

        Assert.Equal(AccountOutcome.TooManyTries, result.Outcome);
        Assert.Equal(expected, result.RetryAfter?.TotalSeconds);
    }

    [Fact]
    public async Task WaitCanAlsoBeADate()
    {
        _http.Respond(RegisterUrl, _ =>
        {
            var answer = Answer(HttpStatusCode.TooManyRequests, "{}");
            answer.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(5));
            return answer;
        });

        var result = await CreateAsync();

        Assert.InRange(result.RetryAfter!.Value.TotalSeconds, 240, 300);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.MethodNotAllowed)]
    [InlineData(HttpStatusCode.NotImplemented)]
    public async Task OldServerSendsPeopleToTheWebsite(HttpStatusCode status)
    {
        _http.Json(RegisterUrl, """{"error":"not_found","message":"No route for POST /launcher/register"}""", status);

        var result = await CreateAsync();

        Assert.Equal(AccountOutcome.NotSupported, result.Outcome);
        Assert.DoesNotContain("route", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PasswordDoesNotFollowARedirect()
    {
        _http.Redirect(RegisterUrl, "https://evil.test/collect");

        var result = await CreateAsync();

        Assert.Equal(AccountOutcome.NotSupported, result.Outcome);
        Assert.Equal([RegisterUrl], _http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://play.lithium.test")]
    [InlineData("not a server")]
    public async Task PasswordIsNeverSentWithoutHttps(string? server)
    {
        var result = await new AccountClient(_http.CreateClient()).CreateAsync(server, "New_Player-1", Password);

        Assert.Equal(AccountOutcome.Unreachable, result.Outcome);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData("ab", Password)]
    [InlineData("has.dot", Password)]
    [InlineData("New_Player-1", "short")]
    [InlineData("New_Player-1", "new player 1")]
    public async Task BadInputNeverReachesTheServer(string username, string password)
    {
        var result = await CreateAsync(username, password);

        Assert.Equal(AccountOutcome.Refused, result.Outcome);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, AccountOutcome.Unreachable)]
    [InlineData(HttpRequestError.ConnectionError, AccountOutcome.Unreachable)]
    [InlineData(HttpRequestError.SecureConnectionError, AccountOutcome.Unreachable)]
    [InlineData(HttpRequestError.ResponseEnded, AccountOutcome.Unclear)]
    [InlineData(HttpRequestError.Unknown, AccountOutcome.Unclear)]
    public async Task LostConnectionIsOnlyCalledAFailureWhenNothingWasSent(HttpRequestError error, AccountOutcome outcome)
    {
        _http.Respond(RegisterUrl, _ => throw new HttpRequestException(error, "broken"));

        var result = await CreateAsync();

        Assert.Equal(outcome, result.Outcome);
        Assert.DoesNotContain("broken", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SilentServerIsNotWaitedForForever()
    {
        _http.Hang(RegisterUrl);

        var result = await new AccountClient(_http.CreateClient(), TimeSpan.FromMilliseconds(100)).CreateAsync(Server, "New_Player-1", Password);

        Assert.Equal(AccountOutcome.Unclear, result.Outcome);
    }

    [Fact]
    public async Task ClosingTheLauncherStopsTheRequest()
    {
        _http.Hang(RegisterUrl);
        using var closing = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new AccountClient(_http.CreateClient()).CreateAsync(Server, "New_Player-1", Password, closing.Token));
    }

    [Theory]
    [InlineData("abc", null)]
    [InlineData(" New_Player-1 ", null)]
    [InlineData("12345678901234567890", "letter")]
    [InlineData("a2345678901234567890", null)]
    [InlineData("a23456789012345678901", "at most 20")]
    [InlineData("", "Pick a username")]
    [InlineData("  ", "Pick a username")]
    [InlineData("ab", "at least 3")]
    [InlineData("new.player", "Dots")]
    [InlineData("new player", "only letters")]
    [InlineData("größe", "only letters")]
    [InlineData("_player", "Start with")]
    [InlineData("-player", "Start with")]
    public void UsernamesAreChecked(string username, string? problem) => AssertProblem(problem, AccountRules.FindUsernameProblem(username));

    [Theory]
    [InlineData("12345678", null)]
    [InlineData("🎉🎉🎉🎉🎉🎉🎉🎉", null)]
    [InlineData("", "Pick a password")]
    [InlineData("1234567", "at least 8")]
    [InlineData("🎉🎉🎉🎉", "at least 8")]
    [InlineData("          ", "spaces")]
    [InlineData("New_Player-1", "same as your username")]
    [InlineData("new player 1!", "same as your username")]
    [InlineData("new player 12", null)]
    public void PasswordsAreChecked(string password, string? problem) =>
        AssertProblem(problem, AccountRules.FindPasswordProblem(password, "New_Player-1"));

    [Fact]
    public void LongestPasswordHas128Characters()
    {
        Assert.Null(AccountRules.FindPasswordProblem(new string('a', 128), "player"));
        AssertProblem("at most 128", AccountRules.FindPasswordProblem(new string('a', 129), "player"));
    }

    [Theory]
    [InlineData("correct horse", "correct horse", null)]
    [InlineData("correct horse", "", "again")]
    [InlineData("correct horse", "Correct horse", "not the same")]
    [InlineData("correct horse", "correct horse ", "not the same")]
    public void ConfirmationMustMatchExactly(string password, string confirmation, string? problem) =>
        AssertProblem(problem, AccountRules.FindConfirmationProblem(password, confirmation));

    [Fact]
    public void BackupFileHasEverythingAPlayerNeeds()
    {
        var account = new NewAccount("New_Player-1", Codes);

        var text = RecoveryCodeFile.Format(account, new Uri(Server), new DateTimeOffset(2027, 1, 2, 23, 0, 0, TimeSpan.FromHours(-5)));

        Assert.Equal("lithiumrr-recovery-codes-New_Player-1.txt", RecoveryCodeFile.FindName(account));
        var lines = text.Split("\r\n");
        Assert.DoesNotContain('\n', string.Concat(lines));
        Assert.Equal("LithiumRR recovery codes", lines[0]);
        Assert.Contains("Username: New_Player-1", lines);
        Assert.Contains("Made on: 2027-01-02", lines);
        Assert.Contains($"{Server}/account/recover", lines);
        Assert.Equal(Codes, lines.Where(line => Codes.Contains(line)));
        Assert.Equal(string.Join("\r\n", Codes), RecoveryCodeFile.FormatCodes(account));
    }

    [Theory]
    [InlineData("..\\..\\evil", "lithiumrr-recovery-codes-evil.txt")]
    [InlineData("a/b:c*d", "lithiumrr-recovery-codes-abcd.txt")]
    [InlineData("🎉", "lithiumrr-recovery-codes-account.txt")]
    public void BackupFileNameIsAlwaysSafe(string username, string expected) =>
        Assert.Equal(expected, RecoveryCodeFile.FindName(new NewAccount(username, Codes)));

    [Fact]
    public async Task BackupFileReplacesAnOlderOne()
    {
        using var workspace = new TestWorkspace();
        var path = Path.Combine(workspace.Root, "new folder", "codes.txt");

        await RecoveryCodeFile.SaveAsync(path, "first");
        await RecoveryCodeFile.SaveAsync(path, "second");

        Assert.Equal("second"u8.ToArray(), await File.ReadAllBytesAsync(path));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void AccountNeverPrintsItsCodes()
    {
        var account = new NewAccount("New_Player-1", Codes);
        var result = new AccountResult(AccountOutcome.Created, "ready") { Account = account };

        Assert.All(Codes, code => Assert.DoesNotContain(code, $"{account} {result}", StringComparison.Ordinal));
    }

    private static void AssertProblem(string? expected, string? problem)
    {
        if (expected is null)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.Contains(expected, problem, StringComparison.Ordinal);
        }
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string json) => new(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(json)) };

    private Task<AccountResult> CreateAsync(string username = "New_Player-1", string password = Password) =>
        new AccountClient(_http.CreateClient()).CreateAsync(Server, username, password);
}
