using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LithiumLauncher.App.ViewModels;
using LithiumLauncher.App.Views;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("App")]
public sealed class AppAccountTests(HeadlessApp app)
{
    private const string Server = "https://play.lithium.test";
    private const string RegisterUrl = $"{Server}/launcher/register";
    private const string GameplayUrl = $"{Server}/lithium/gameplay/config";
    private const string Password = AccountClientTests.Password;

    [Fact]
    public Task NewPlayerMakesAnAccountAndSavesTheCodes() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        harness.Http.Json(RegisterUrl, AccountClientTests.CreatedJson(), HttpStatusCode.Created);
        Assert.Contains("No email required. Separate from your Steam account.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("account-form");

        Fill(account);
        await account.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(AccountPage.Codes, account.Page);
        Assert.Equal("", account.Username + account.Password + account.Confirmation);
        Assert.DoesNotContain(PasswordBoxes(harness), box => box.Text?.Length > 0);
        Assert.Contains("Save Your Recovery Codes", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Welcome, New_Player-1!", harness.VisibleText, StringComparison.Ordinal);
        AssertCodes(harness, areShown: false);
        Assert.Contains("click Switch Account in the game, then +.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("account-codes-hidden");

        account.ToggleCodesCommand.Execute(null);
        AssertCodes(harness, areShown: true);
        harness.Capture("account-codes");

        Assert.Contains("Copy All Codes", ButtonLabels(harness));
        await account.CopyCodesCommand.ExecuteAsync(null);
        Assert.Equal(string.Join("\r\n", AccountClientTests.Codes), harness.Shell.Copied);
        Assert.Contains("Copied!", ButtonLabels(harness));

        harness.Shell.FileToSave = Path.Combine(harness.Workspace.Root, "documents", "my codes.txt");
        await account.SaveCodesCommand.ExecuteAsync(null);
        Assert.Equal("lithiumrr-recovery-codes-New_Player-1.txt", harness.Shell.SuggestedFileName);
        var saved = await File.ReadAllTextAsync(harness.Shell.FileToSave);
        Assert.All(AccountClientTests.Codes, code => Assert.Contains(code, saved, StringComparison.Ordinal));
        Assert.DoesNotContain(Password, saved, StringComparison.Ordinal);
        Assert.Contains("Saved as my codes.txt.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("account-codes-saved");

        account.FinishCommand.Execute(null);
        Assert.False(account.IsOpen);
        Assert.False(account.AreCodesShown);
        Assert.Empty(account.ShownCodes);
        AssertCodes(harness, areShown: false);
    });

    [Fact]
    public Task CodesCanBeSavedWithoutShowingThem() => app.RunAsync(async () =>
    {
        using var harness = await OpenCodesAsync();
        var account = harness.Main.Account;
        Assert.Equal("Show Codes, Save Backup .txt, Copy All Codes, I Saved My Codes — Done", string.Join(", ", ButtonLabels(harness)));

        await account.SaveCodesCommand.ExecuteAsync(null);
        Assert.False(account.FinishCommand.CanExecute(null));
        Assert.Null(account.SaveResult);

        harness.Shell.FileToSave = Path.Combine(harness.Workspace.Root, "codes.txt");
        await account.SaveCodesCommand.ExecuteAsync(null);

        var saved = await File.ReadAllTextAsync(harness.Shell.FileToSave);
        Assert.All(AccountClientTests.Codes, code => Assert.Contains(code, saved, StringComparison.Ordinal));
        AssertCodes(harness, areShown: false);
        harness.Capture("account-codes-hidden-saved");
        Assert.True(account.FinishCommand.CanExecute(null));
    });

    [Fact]
    public Task CodesCanBeCopiedWithoutShowingThem() => app.RunAsync(async () =>
    {
        using var harness = await OpenCodesAsync();
        var account = harness.Main.Account;

        harness.Shell.IsClipboardBroken = true;
        await account.CopyCodesCommand.ExecuteAsync(null);
        Assert.False(account.FinishCommand.CanExecute(null));

        harness.Shell.IsClipboardBroken = false;
        await account.CopyCodesCommand.ExecuteAsync(null);
        Assert.Equal(string.Join("\r\n", AccountClientTests.Codes), harness.Shell.Copied);
        AssertCodes(harness, areShown: false);
        Assert.True(account.FinishCommand.CanExecute(null));
    });

    [Fact]
    public Task CodesCanBeHiddenAgain() => app.RunAsync(async () =>
    {
        using var harness = await OpenCodesAsync();
        var account = harness.Main.Account;
        Assert.Contains("Save, copy, or show your codes first.", harness.VisibleText, StringComparison.Ordinal);

        account.ToggleCodesCommand.Execute(null);
        Assert.Equal("Hide Codes", Assert.Single(ButtonLabels(harness), label => label?.EndsWith("e Codes", StringComparison.Ordinal) == true));
        Assert.DoesNotContain("Save, copy, or show your codes first.", harness.VisibleText, StringComparison.Ordinal);

        account.ToggleCodesCommand.Execute(null);
        AssertCodes(harness, areShown: false);
        Assert.Contains("Show Codes", ButtonLabels(harness));
        Assert.True(account.FinishCommand.CanExecute(null));
    });

    [Fact]
    public Task NextAccountStartsHiddenAgain() => app.RunAsync(async () =>
    {
        using var harness = await OpenCodesAsync();
        var account = harness.Main.Account;
        account.ToggleCodesCommand.Execute(null);
        account.FinishCommand.Execute(null);

        account.Open();
        Fill(account);
        await account.SubmitCommand.ExecuteAsync(null);

        Assert.True(account.IsCodes);
        AssertCodes(harness, areShown: false);
        Assert.False(account.FinishCommand.CanExecute(null));
    });

    [Fact]
    public Task PasswordAndCodesAreNeverWrittenToDisk() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        foreach (var (status, body) in new[] { (HttpStatusCode.BadRequest, "{}"), (HttpStatusCode.InternalServerError, "oops"), (HttpStatusCode.Created, AccountClientTests.CreatedJson()) })
        {
            harness.Http.Json(RegisterUrl, body, status);
            Fill(account);
            await account.SubmitCommand.ExecuteAsync(null);
        }

        harness.Shell.IsClipboardBroken = true;
        await account.CopyCodesCommand.ExecuteAsync(null);
        harness.Shell.FileToSave = harness.Workspace.Root;
        await account.SaveCodesCommand.ExecuteAsync(null);
        Assert.True(account.HasSaveFailed);
        account.CloseCommand.Execute(null);

        var logged = string.Join('\n', Directory.GetFiles(harness.Workspace.Root, "*", SearchOption.AllDirectories).Select(ReadShared));
        Assert.Contains("create account: Created", logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, logged, StringComparison.Ordinal);
        Assert.DoesNotContain("New_Player-1", logged, StringComparison.Ordinal);
        Assert.All(AccountClientTests.Codes, code => Assert.DoesNotContain(code, logged, StringComparison.Ordinal));
    });

    [Fact]
    public Task MistakesAreShownBeforeAnythingIsSent() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        Assert.False(account.HasUsernameProblem || account.HasPasswordProblem || account.HasConfirmationProblem);

        await account.SubmitCommand.ExecuteAsync(null);
        Assert.Contains("Pick a username.", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Pick a password.", harness.VisibleText, StringComparison.Ordinal);

        (account.Username, account.Password, account.Confirmation) = ("new.player", "1234567", "12345678");
        Assert.Contains("Dots are not allowed.", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Use at least 8 characters.", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("The two passwords are not the same.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("account-mistakes");

        (account.Username, account.Password, account.Confirmation) = ("NewPlayer", "new-player", "new-player");
        Assert.Contains("Your password cannot be the same as your username.", harness.VisibleText, StringComparison.Ordinal);
        await account.SubmitCommand.ExecuteAsync(null);

        Assert.True(account.IsForm);
        Assert.DoesNotContain(RegisterUrl, harness.Http.Requests);
    });

    [Fact]
    public Task HintsStayQuietWhileSomeoneIsTyping() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;

        (account.Username, account.Password, account.Confirmation) = ("ne", "corr", "c");
        Assert.False(account.HasUsernameProblem || account.HasPasswordProblem || account.HasConfirmationProblem);

        account.Username = "new.";
        Assert.True(account.HasUsernameProblem);
        Fill(account);
        Assert.False(account.HasUsernameProblem || account.HasPasswordProblem || account.HasConfirmationProblem);
        account.Confirmation = "correct horse 8";
        Assert.True(account.HasConfirmationProblem);
    });

    [Fact]
    public Task TakenNameIsShownAtTheNameUntilItChanges() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        harness.Http.Json(RegisterUrl, """{"error":"username_taken","message":"That username is taken."}""", HttpStatusCode.Conflict);
        Fill(account);

        await account.SubmitCommand.ExecuteAsync(null);

        Assert.Equal("That username is taken.", account.UsernameProblem);
        Assert.Null(account.Problem);
        Assert.Equal(Password, account.Password);
        harness.Capture("account-name-taken");

        account.Username = "Other_Player";
        Assert.False(account.HasUsernameProblem);
        harness.Http.Json(RegisterUrl, AccountClientTests.CreatedJson("Other_Player"), HttpStatusCode.Created);
        await account.SubmitCommand.ExecuteAsync(null);
        Assert.True(account.IsCodes);
    });

    [Fact]
    public Task RefusedPasswordIsShownAtThePasswordUntilItChanges() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        harness.Http.Json(RegisterUrl, """{"error":"That password is too easy to guess.","field":"password"}""", HttpStatusCode.BadRequest);
        Fill(account);

        await account.SubmitCommand.ExecuteAsync(null);

        Assert.Equal("That password is too easy to guess.", account.PasswordProblem);
        Assert.Null(account.UsernameProblem);
        Assert.Null(account.Problem);
        account.Password = "a much better one";
        Assert.False(account.HasPasswordProblem);
    });

    [Theory]
    [InlineData(600, "^Try again in (10:00|9:5[0-9])$")]
    [InlineData(4000, "^Try again in 1:06:[0-4][0-9]$")]
    [InlineData(86400, "^Try again in (24:00:00|23:59:5[0-9])$")]
    public Task LongWaitsAreEasyToRead(int seconds, string label) => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        LimitFor(harness, TimeSpan.FromSeconds(seconds));
        Fill(harness.Main.Account);

        await harness.Main.Account.SubmitCommand.ExecuteAsync(null);

        Assert.Matches(label, harness.Main.Account.SubmitLabel);
    });

    [Fact]
    public Task TooManyTriesCountsDown() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        LimitFor(harness, TimeSpan.FromSeconds(90));
        Fill(account);
        await account.SubmitCommand.ExecuteAsync(null);

        Assert.Matches(@"^Try again in 1:(30|2\d)$", account.SubmitLabel);
        Assert.False(account.SubmitCommand.CanExecute(null));
        Assert.Contains("Too many sign-ups from your network.", harness.VisibleText, StringComparison.Ordinal);
        harness.Capture("account-wait");

        account.CloseCommand.Execute(null);
        account.Open();
        Assert.False(account.SubmitCommand.CanExecute(null));
    });

    [Fact]
    public Task ButtonComesBackAfterTheWait() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        LimitFor(harness, TimeSpan.FromSeconds(1));
        Fill(account);
        await account.SubmitCommand.ExecuteAsync(null);
        Assert.Equal("Try again in 0:01", account.SubmitLabel);

        await AppHarness.WaitForAsync(() => account.SubmitCommand.CanExecute(null));

        Assert.Equal("Create Account", account.SubmitLabel);
        Assert.Null(account.Problem);
        Assert.Equal(Password, account.Password);
    });

    [Fact]
    public Task OldServerOffersTheWebsiteWithOneClick() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        harness.Http.Json(RegisterUrl, """{"error":"not_found"}""", HttpStatusCode.NotFound);
        Fill(account);

        await account.SubmitCommand.ExecuteAsync(null);

        Assert.True(account.IsBrowser);
        Assert.Equal("", account.Username + account.Password + account.Confirmation);
        Assert.Contains("Continue in Browser", ButtonLabels(harness));
        harness.Capture("account-browser");
        account.OpenBrowserCommand.Execute(null);
        Assert.Equal($"{Server}/register", harness.Shell.Opened?.ToString());
        Assert.False(account.IsOpen);
    });

    [Fact]
    public Task UnclearAnswerOffersTheSignInPage() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        harness.Http.Json(RegisterUrl, "oops", HttpStatusCode.BadGateway);
        Fill(account);

        await account.SubmitCommand.ExecuteAsync(null);

        Assert.Contains("It is not clear whether your account was made.", harness.VisibleText, StringComparison.Ordinal);
        Assert.Contains("Open Sign-in Page", ButtonLabels(harness));
        harness.Capture("account-unclear");
        account.OpenSignInCommand.Execute(null);
        Assert.Equal($"{Server}/www/login", harness.Shell.Opened?.ToString());
    });

    [Fact]
    public Task UpdateAndSignUpNeverRunTogether() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        Assert.Null(account.UpdateBlocker);
        harness.Http.Json(RegisterUrl, AccountClientTests.CreatedJson(), HttpStatusCode.Created);
        Fill(account);
        await account.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(CreateAccountViewModel.FinishFirst, account.UpdateBlocker);
        account.CloseCommand.Execute(null);
        Assert.Null(account.UpdateBlocker);

        var blocked = new CreateAccountViewModel(harness.Services, harness.Shell, () => true);
        blocked.Open();
        Fill(blocked);
        var sent = harness.Http.Requests.Count(url => url == RegisterUrl);
        await blocked.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(CreateAccountViewModel.UpdateFirst, blocked.Problem);
        Assert.Equal(sent, harness.Http.Requests.Count(url => url == RegisterUrl));
    });

    [Fact]
    public Task PasswordsAreHiddenUntilShown() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        Fill(account);
        _ = harness.VisibleText;
        var boxes = PasswordBoxes(harness);
        Assert.Equal(2, boxes.Length);
        Assert.All(boxes, box => Assert.False(box.RevealPassword));

        account.TogglePasswordCommand.Execute(null);
        Assert.Equal([true, false], boxes.Select(box => box.RevealPassword));
        Assert.Equal(("Hide", "Show"), (account.PasswordToggle, account.ConfirmationToggle));
        account.ToggleConfirmationCommand.Execute(null);
        Assert.Equal([true, true], boxes.Select(box => box.RevealPassword));
        harness.Capture("account-shown");

        account.CloseCommand.Execute(null);
        account.Open();
        Assert.False(account.IsPasswordShown || account.IsConfirmationShown);
        Assert.Equal("", account.Password);
    });

    [Fact]
    public Task KeyboardIsEnoughToSignUp() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        var account = harness.Main.Account;
        harness.Http.Json(RegisterUrl, AccountClientTests.CreatedJson(), HttpStatusCode.Created);
        _ = harness.VisibleText;
        await AppHarness.WaitForAsync(() => (TopLevel.GetTopLevel(harness.Window)?.FocusManager?.GetFocusedElement() as Control)?.Name == "UsernameBox");

        harness.Window.KeyTextInput("New_Player-1");
        Press(harness, Key.Tab, PhysicalKey.Tab);
        harness.Window.KeyTextInput(Password);
        Press(harness, Key.Tab, PhysicalKey.Tab);
        Press(harness, Key.Tab, PhysicalKey.Tab);
        harness.Window.KeyTextInput(Password);
        Assert.Equal(("New_Player-1", Password, Password), (account.Username, account.Password, account.Confirmation));
        Press(harness, Key.Enter, PhysicalKey.Enter);
        await AppHarness.WaitForAsync(() => account.IsCodes);

        Press(harness, Key.Escape, PhysicalKey.Escape);
        Assert.True(account.IsCodes);
    });

    [Fact]
    public Task EverythingFitsInTheSmallestWindow() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        harness.Window.Width = harness.Window.MinWidth;
        harness.Window.Height = harness.Window.MinHeight;
        var account = harness.Main.Account;
        LimitFor(harness, TimeSpan.FromSeconds(90));
        Fill(account);
        await account.SubmitCommand.ExecuteAsync(null);
        (account.Username, account.Password) = ("new.player", "1234567");
        _ = harness.VisibleText;
        AssertInside(harness);
        harness.Capture("account-small-form");

        account.CloseCommand.Execute(null);
        harness.Capture("account-small-play");
        var card = harness.Window.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("bar") && border.GetVisualDescendants().OfType<Button>().Any(button => button.Content as string == "Leaderboards"));
        var links = card.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(6, links.Length);
        Assert.All(links, link => Assert.True(
            new Rect(card.Bounds.Size).Contains(new Rect(link.TranslatePoint(default, card)!.Value, link.Bounds.Size)),
            $"{link.Content} is cut off."));
    });

    [Fact]
    public Task CodesFitInTheSmallestWindow() => app.RunAsync(async () =>
    {
        using var harness = await OpenAsync();
        harness.Window.Width = harness.Window.MinWidth;
        harness.Window.Height = harness.Window.MinHeight;
        harness.Http.Json(RegisterUrl, AccountClientTests.CreatedJson("WWWWWWWWWWWWWWWWWWWW"), HttpStatusCode.Created);
        Fill(harness.Main.Account);
        await harness.Main.Account.SubmitCommand.ExecuteAsync(null);
        harness.Shell.IsClipboardBroken = true;
        await harness.Main.Account.CopyCodesCommand.ExecuteAsync(null);
        _ = harness.VisibleText;
        AssertInside(harness);

        harness.Main.Account.ToggleCodesCommand.Execute(null);
        _ = harness.VisibleText;
        AssertInside(harness);
        harness.Capture("account-small-codes");
    });

    private static async Task<AppHarness> OpenAsync()
    {
        var harness = AppHarness.ForPlayer(AppHarness.ReadyConfig);
        harness.Http.Json(GameplayUrl, GameplayTests.LiveConfig);
        await harness.StartAsync();
        harness.Main.Play.Live.CreateAccountCommand.Execute(null);
        Assert.True(harness.Main.Account.IsForm);
        Assert.Null(harness.Shell.Opened);
        return harness;
    }

    private static async Task<AppHarness> OpenCodesAsync()
    {
        var harness = await OpenAsync();
        harness.Http.Json(RegisterUrl, AccountClientTests.CreatedJson(), HttpStatusCode.Created);
        Fill(harness.Main.Account);
        await harness.Main.Account.SubmitCommand.ExecuteAsync(null);
        Assert.True(harness.Main.Account.IsCodes);
        return harness;
    }

    private static void AssertCodes(AppHarness harness, bool areShown) =>
        Assert.All(AccountClientTests.Codes, code => Assert.Equal(areShown, harness.VisibleText.Contains(code, StringComparison.Ordinal)));

    private static void Fill(CreateAccountViewModel account) =>
        (account.Username, account.Password, account.Confirmation) = ("New_Player-1", Password, Password);

    private static void LimitFor(AppHarness harness, TimeSpan wait) => harness.Http.Respond(RegisterUrl, _ =>
    {
        var answer = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("""{"error":"rate_limited"}""")) };
        answer.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
        return answer;
    });

    private static void Press(AppHarness harness, Key key, PhysicalKey physicalKey)
    {
        harness.Window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        harness.Window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static CreateAccountView View(AppHarness harness) => harness.Window.GetVisualDescendants().OfType<CreateAccountView>().Single();

    private static TextBox[] PasswordBoxes(AppHarness harness) =>
        [.. View(harness).GetVisualDescendants().OfType<TextBox>().Where(box => box.PasswordChar != default)];

    private static string?[] ButtonLabels(AppHarness harness)
    {
        Dispatcher.UIThread.RunJobs();
        return [.. View(harness).GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).Select(button => button.Content as string)];
    }

    private static void AssertInside(AppHarness harness)
    {
        var window = new Rect(harness.Window.ClientSize);
        var controls = View(harness).GetVisualDescendants().OfType<Control>().Where(control => control is Button or TextBox or TextBlock && control.IsEffectivelyVisible).ToArray();
        Assert.NotEmpty(controls);
        Assert.All(controls, control =>
        {
            var corner = control.TranslatePoint(default, harness.Window)!.Value;
            Assert.True(window.Contains(new Rect(corner, control.Bounds.Size)), $"{control} is outside the window.");
        });
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
