using FakeDepotDownloader;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

[Collection("Steam")]
public sealed class SteamSessionTests : IDisposable
{
    private const string Password = "correct-horse-battery";
    private const string Code = "R2D2C";

    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly List<DepotDownloadUpdate> _updates = [];
    private readonly HashSet<string> _tokensBefore = FindTokens();

    [Fact]
    public async Task DownloadSucceedsAndLeavesNoSteamTokenBehind()
    {
        var result = await RunAsync(new StubSteam("player_one", Password));

        Assert.True(result.Succeeded, result.Problem?.Message);
        Assert.False(result.TokenLeftoversRemain);
        Assert.Contains(_updates, update => update.Fraction == 0.25);
        Assert.Contains(_updates, update => update.Line?.StartsWith("Pre-allocating ", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(_log.Lines, line => line.Contains("Pre-allocating", StringComparison.Ordinal));
        AssertNoTraces("player_one");
    }

    [Fact]
    public async Task AuthenticatorCodeIsForwardedAndRetried()
    {
        var steam = new StubSteam("guard_app", Password, "WRONG", Code);

        var result = await RunAsync(steam);

        Assert.True(result.Succeeded, result.Problem?.Message);
        Assert.Equal([false, true], steam.Challenges.Select(challenge => challenge.PreviousCodeRejected));
        Assert.All(steam.Challenges, challenge => Assert.Equal(SteamGuardMethod.AuthenticatorApp, challenge.Method));
        AssertNoTraces("guard_app");
    }

    [Fact]
    public async Task EmailCodeIsForwardedWithItsHint()
    {
        var steam = new StubSteam("guard_email", Password, Code);

        Assert.True((await RunAsync(steam)).Succeeded);

        var challenge = Assert.Single(steam.Challenges);
        Assert.Equal(SteamGuardMethod.Email, challenge.Method);
        Assert.Equal("p***r@example.com", challenge.EmailHint);
    }

    [Fact]
    public async Task MobileConfirmationIsAnnounced()
    {
        var steam = new StubSteam("mobile", Password);

        Assert.True((await RunAsync(steam)).Succeeded);

        Assert.Equal([true, false], steam.MobileNotices.ToArray());
    }

    [Fact]
    public async Task MobileNoticesNeverOvertakeEachOther()
    {
        var steam = new StubSteam("mobile", Password) { MobileNoticeDelay = TimeSpan.FromMilliseconds(600) };

        Assert.True((await RunAsync(steam)).Succeeded);

        Assert.Equal([true, false], steam.MobileNotices.ToArray());
    }

    [Fact]
    public async Task PlayerCanTypeACodeInsteadOfUsingThePhone()
    {
        var steam = new StubSteam("mobile_waits", Password, Code) { AnswerMobileWait = wait => wait.UseCode() };

        var result = await RunAsync(steam).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(result.Succeeded, result.Problem?.Message);
        Assert.Equal(SteamGuardMethod.AuthenticatorApp, Assert.Single(steam.Challenges).Method);
        Assert.Equal([true, false], steam.MobileNotices.ToArray());
        AssertNoTraces("mobile_waits");
    }

    [Fact]
    public async Task WaitingForThePhoneCanBeCancelled()
    {
        var steam = new StubSteam("mobile_waits", Password) { AnswerMobileWait = wait => wait.Cancel() };

        var result = await RunAsync(steam).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Contains("cancelled", result.Problem?.Message, StringComparison.Ordinal);
        Assert.Empty(steam.Challenges);
        Assert.Equal([true, false], steam.MobileNotices.ToArray());
    }

    [Fact]
    public async Task CancelWorksWhileTheToolIsSilent()
    {
        using var cancellation = new CancellationTokenSource();
        var steam = new StubSteam("mobile_waits", Password) { AnswerMobileWait = _ => cancellation.CancelAfter(500) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(steam, cancellation.Token).WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Theory]
    [InlineData("mobile_waits", true)]
    [InlineData("mobile_waits", false)]
    [InlineData("mobile_late", true)]
    [InlineData("mobile_late", false)]
    public async Task PhoneWaitCanBeLeftWhileTheToolIsSilent(string username, bool typesCode)
    {
        var steam = new StubSteam(username, Password, Code)
        {
            AnswerMobileWait = wait => _ = Task.Delay(500).ContinueWith(_ => (typesCode ? wait.UseCode : wait.Cancel)(), TaskScheduler.Default)
        };

        var result = await RunAsync(steam).WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(typesCode, result.Succeeded);
        Assert.Equal(typesCode ? 1 : 0, steam.Challenges.Count);
        Assert.Equal([true, false], steam.MobileNotices.ToArray());
    }

    [Fact]
    public async Task CancellingTheCodePromptStopsTheTool()
    {
        var result = await RunAsync(new StubSteam("guard_app", Password, [null])).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.False(result.Succeeded);
        Assert.Contains("cancelled", result.Problem?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WrongPasswordIsExplainedAndNeverLogged()
    {
        const string Wrong = "hunter2-wrong-password";

        var result = await RunAsync(new StubSteam("player_two", Wrong));

        Assert.False(result.Succeeded);
        Assert.Equal(SteamProblemKind.WrongPassword, result.Problem?.Kind);
        AssertNoTraces("player_two", Wrong);
    }

    [Fact]
    public async Task PasswordSymbolsReachSteamUnchanged()
    {
        var everySymbol = string.Concat(Enumerable.Range(' ', '~' - ' ' + 1).Select(value => (char)value));

        var result = await RunAsync(new StubSteam("symbols", everySymbol));

        Assert.True(result.Succeeded, result.Problem?.Message);
    }

    [Fact]
    public async Task UnownedGameIsReportedEvenWhenTheToolExitsNormally()
    {
        var result = await RunAsync(new StubSteam("notowned", Password));

        Assert.False(result.Succeeded);
        Assert.Contains("library", result.Problem?.Message, StringComparison.Ordinal);
        AssertNoTraces("notowned");
    }

    [Theory]
    [InlineData("throttled", SteamProblemKind.RateLimited)]
    [InlineData("offline", SteamProblemKind.NoConnection)]
    [InlineData("dropped", SteamProblemKind.ConnectionLost)]
    [InlineData("diskfull", SteamProblemKind.DiskFull)]
    [InlineData("mystery", SteamProblemKind.ToolStopped)]
    public async Task FailuresOfTheToolAreExplained(string username, SteamProblemKind expected)
    {
        var result = await RunAsync(new StubSteam(username, Password));

        Assert.False(result.Succeeded);
        Assert.Equal(expected, result.Problem?.Kind);
        AssertNoTraces(username);
    }

    [Theory]
    [InlineData("vanishes")]
    [InlineData("instant")]
    public async Task ToolThatCannotRunOnThisPcIsExplained(string username)
    {
        var result = await RunAsync(new StubSteam(username, Password)).WaitAsync(TimeSpan.FromSeconds(30));

        const uint MissingLibrary = 0xC0000135;
        var reported = OperatingSystem.IsWindows() ? unchecked((int)MissingLibrary) : (int)(MissingLibrary & 0xFF);
        Assert.Equal(SteamProblem.FromExitCode(reported), result.Problem);
    }

    [Fact]
    public async Task FileNamesInProgressLinesAreNotProblems()
    {
        var result = await RunAsync(new StubSteam("oddnames", Password));

        Assert.True(result.Succeeded, result.Problem?.Message);
    }

    [Fact]
    public async Task ConnectionProblemsTheToolRecoversFromAreNotFailures()
    {
        var result = await RunAsync(new StubSteam("reconnects", Password));

        Assert.True(result.Succeeded, result.Problem?.Message);
    }

    [Fact]
    public async Task ToolRemovedByAntivirusIsExplained()
    {
        var runner = new DepotDownloaderRunner(ComponentManifest.LoadEmbedded().Game, _workspace.Paths, _log);
        using var credentials = new SteamCredentials("player_one", Password);
        var gone = new DepotDownloadRequest(Path.Combine(_workspace.Root, "gone.exe"), _workspace.GameDirectory, false);

        var result = await runner.RunAsync(gone, credentials, new StubSteam("player_one", Password));

        Assert.Equal(SteamProblemKind.ToolBlocked, result.Problem?.Kind);
        Assert.False(File.Exists(_workspace.Paths.TokenJournal));
    }

    [Fact]
    public async Task CancellationKillsTheToolAndErasesItsToken()
    {
        using var cancellation = new CancellationTokenSource();
        var running = RunAsync(
            new StubSteam("hang", Password),
            cancellation.Token,
            update =>
            {
                if (update.Fraction is not null)
                {
                    cancellation.Cancel();
                }
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(30)));

        AssertNoTraces("hang");
    }

    [Fact]
    public async Task PasswordIsNeverPlacedOnTheCommandLine()
    {
        using var credentials = new SteamCredentials("player_one", Password);
        var runner = new DepotDownloaderRunner(ComponentManifest.LoadEmbedded().Game, _workspace.Paths, _log);

        var start = runner.BuildStartInfo(new DepotDownloadRequest(TestComponents.FakeToolPath, _workspace.GameDirectory, true), credentials);

        Assert.DoesNotContain(Password, start.ArgumentList);
        Assert.DoesNotContain("-password", start.ArgumentList);
        Assert.DoesNotContain("-remember-password", start.ArgumentList);
        Assert.Contains("6426603215211043630", start.ArgumentList);
        Assert.Contains("-validate", start.ArgumentList);
        await Task.CompletedTask;
    }

    [Fact]
    public void LeftoversFromACrashAreErasedAtTheNextStart()
    {
        var storage = Path.Combine(_workspace.Root, "storage");
        var journal = _workspace.Paths.TokenJournal;
        var existing = _workspace.Write("storage/other/account.config", "belongs to the user");
        _workspace.Write("app/steam-session.pending.json", """["other/account.config"]""");
        var leftover = _workspace.Write("storage/Url.abc/AssemFiles/account.config", "token");

        Assert.True(SteamTokenGuard.Recover(storage, journal));

        Assert.False(File.Exists(leftover));
        Assert.True(File.Exists(existing));
        Assert.False(File.Exists(journal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-password")]
    [InlineData("two words")]
    [InlineData("quote\"name")]
    public void UnsafeAccountNamesAreRejected(string username) =>
        Assert.Throws<LithiumLauncher.Core.LauncherException>(() => new SteamCredentials(username, Password));

    [Fact]
    public void PasswordsSteamCannotAcceptAreExplained()
    {
        var exception = Assert.Throws<LauncherException>(() => new SteamCredentials("player_one", "p\u00e4ssw\u00f6rd"));

        Assert.Contains("accents", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("p\u00e4ssw\u00f6rd", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CredentialsNeverPrintThemselves()
    {
        using var credentials = new SteamCredentials("player_one", Password);

        Assert.DoesNotContain("player_one", credentials.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Password, credentials.ToString(), StringComparison.Ordinal);
    }

    public void Dispose() => _workspace.Dispose();

    private static HashSet<string> FindTokens() => Directory.Exists(SteamTokenGuard.DefaultStorageRoot)
        ? Directory.EnumerateFiles(SteamTokenGuard.DefaultStorageRoot, SteamTokenGuard.TokenFileName, SearchOption.AllDirectories).ToHashSet()
        : [];

    private async Task<DepotDownloadResult> RunAsync(
        StubSteam steam,
        CancellationToken cancellationToken = default,
        Action<DepotDownloadUpdate>? onUpdate = null)
    {
        Directory.CreateDirectory(_workspace.GameDirectory);
        var runner = new DepotDownloaderRunner(ComponentManifest.LoadEmbedded().Game, _workspace.Paths, _log);
        using var credentials = await steam.RequestCredentialsAsync("test", cancellationToken);
        return await runner.RunAsync(
            new DepotDownloadRequest(TestComponents.FakeToolPath, _workspace.GameDirectory, false),
            credentials!,
            steam,
            new Relay(update =>
            {
                lock (_updates)
                {
                    _updates.Add(update);
                }

                onUpdate?.Invoke(update);
            }),
            cancellationToken);
    }

    private void AssertNoTraces(string username, string password = Password)
    {
        Assert.Equal(_tokensBefore, FindTokens());
        Assert.False(File.Exists(_workspace.Paths.TokenJournal));
        string[] secrets = [username, password, Code, "synthetic-refresh-token"];
        var visible = _log.Lines.Concat(_updates.Select(update => update.Line ?? "")).ToArray();
        Assert.NotEmpty(visible);
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(visible, line => line.Contains(secret, StringComparison.OrdinalIgnoreCase));
            foreach (var file in Directory.EnumerateFiles(_workspace.Root, "*", SearchOption.AllDirectories))
            {
                Assert.DoesNotContain(secret, File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private sealed class Relay(Action<DepotDownloadUpdate> handler) : IProgress<DepotDownloadUpdate>
    {
        public void Report(DepotDownloadUpdate value) => handler(value);
    }
}
