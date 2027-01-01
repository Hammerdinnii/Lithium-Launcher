using System.ComponentModel;
using System.Net;
using System.Text;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Plugins;
using LithiumLauncher.Core.Updates;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class SelfUpdateTests : IDisposable
{
    private const string Hash = "5c6f62b231499ddabb249dc23055b138d78ba313321341cc5550de1d86638a52";
    private const string OtherHash = "b6b4f46eda4119b335c7c242a315e41a0149c632efb39b5ff488cd0f438e94b1";
    private const string Name = TestRelease.AssetName;

    private static readonly Uri Server = new("https://play.lithium.test/");

    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly StubHttpHandler _http = new();
    private readonly StubStorage _storage = new();
    private readonly StubUpdateProcesses _processes = new();
    private readonly List<UpdateProgress> _progress = [];
    private readonly int _launcherId = Random.Shared.Next(1_000_000, int.MaxValue);
    private readonly TestRelease _release;
    private UpdateSignal? _signal;
    private bool _isGameRunning;

    public SelfUpdateTests()
    {
        _release = new TestRelease(_http);
        TestPrograms.Write(Target, "launcher 1.2.0");
        _processes.OnStart = (_, _) => _signal = UpdateSignal.Raise(_launcherId);
    }

    private string Target => Path.Combine(_workspace.Root, "my launcher", "LithiumRR-Launcher (1).exe");

    private string Staged => Path.Combine(_workspace.Paths.Updates, "LithiumRR-Launcher-1.3.0.exe");

    private string[] Downloads => Directory.Exists(_workspace.Paths.Updates) ? Directory.GetFileSystemEntries(_workspace.Paths.Updates) : [];

    [Theory]
    [InlineData("1.3.0", "1.2.0")]
    [InlineData("1.10.0", "1.9.9")]
    [InlineData("2.0.0", "1.99.99")]
    [InlineData("1.3.0", "1.3.0-beta.2")]
    [InlineData("1.3.0-beta.10", "1.3.0-beta.9")]
    public async Task NewerVersionIsInstalled(string version, string current)
    {
        new TestRelease(_http, version).Publish();

        await CreateUpdater(current).UpdateAsync(new UpdateRequest(version));

        Assert.Equal(Path.Combine(_workspace.Paths.Updates, $"LithiumRR-Launcher-{version}.exe"), Assert.Single(_processes.Started).Path);
    }

    [Theory]
    [InlineData("1.3.0", "1.3.0")]
    [InlineData("1.2.9", "1.3.0")]
    [InlineData("1.3.0-beta.1", "1.3.0")]
    [InlineData("1.3.0", "1.10.0")]
    [InlineData("", "1.2.0")]
    [InlineData("latest", "1.2.0")]
    [InlineData("1.3.0/../../evil", "1.2.0")]
    [InlineData("v1.3.0", "1.2.0")]
    [InlineData(" 1.3.0", "1.2.0")]
    [InlineData("1.3.0", "unknown")]
    public async Task SameOlderOrInvalidVersionIsIgnored(string version, string current)
    {
        _release.Publish();

        await Assert.ThrowsAsync<LauncherException>(() => CreateUpdater(current).UpdateAsync(new UpdateRequest(version)));

        Assert.Empty(_http.Requests);
        Assert.Empty(_processes.Started);
    }

    [Theory]
    [InlineData("https://github.com/Hammerdinnii/Lithium-Launcher/releases/download/v1.3.0/x.exe")]
    [InlineData("https://objects.githubusercontent.com/x")]
    [InlineData("https://release-assets.githubusercontent.com/x?sig=1")]
    [InlineData("https://play.lithium.test/launcher.exe")]
    [InlineData("https://GITHUB.com/x")]
    public void TrustedHostsPass(string address) => Assert.True(PluginSource.IsAllowedForUpdate(new Uri(address), Server));

    [Theory]
    [InlineData("http://github.com/x")]
    [InlineData("http://play.lithium.test/x")]
    [InlineData("https://github.com.evil.test/x")]
    [InlineData("https://evilgithub.com/x")]
    [InlineData("https://raw.githubusercontent.com/x")]
    [InlineData("https://gist.github.com/x")]
    [InlineData("https://evil.test/github.com/x")]
    [InlineData("https://user:password@github.com/x")]
    [InlineData("https://github.com@evil.test/x")]
    [InlineData("https://github.com:8443/x")]
    [InlineData("https://127.0.0.1/x")]
    [InlineData("ftp://github.com/x")]
    [InlineData("file:///C:/x.exe")]
    public void OtherHostsAreRejected(string address) => Assert.False(PluginSource.IsAllowedForUpdate(new Uri(address), Server));

    [Fact]
    public void ServerHostIsOnlyTrustedWhenItIsPassedIn() =>
        Assert.False(PluginSource.IsAllowedForUpdate(new Uri("https://play.lithium.test/launcher.exe"), null));

    [Theory]
    [InlineData($"{Hash}  {Name}")]
    [InlineData($"{Hash} *{Name}")]
    [InlineData($"{Hash}\t{Name}")]
    [InlineData($"{Hash} {Name}")]
    [InlineData($"{Hash}  ./{Name}")]
    [InlineData($"\uFEFF{Hash}  {Name}")]
    [InlineData($"{OtherHash}  LithiumGameplay.dll\r\n{Hash}  {Name}\r\n")]
    [InlineData($"# comment\n\n{Hash}  {Name}\n{Hash} *{Name}\n")]
    public void ChecksumIsFound(string content) => Assert.Equal(Hash, ChecksumList.Find(content, Name));

    [Fact]
    public void UppercaseChecksumBecomesLowercase() => Assert.Equal(Hash, ChecksumList.Find($"{Hash.ToUpperInvariant()}  {Name}", Name));

    [Theory]
    [InlineData("")]
    [InlineData(Hash)]
    [InlineData($"{Hash}{Name}")]
    [InlineData($"{Hash}a  {Name}")]
    [InlineData($"{Hash}  other.exe")]
    [InlineData($"{Hash}  not-{Name}")]
    [InlineData($"{Hash}  {Name}.old")]
    [InlineData($"{Hash}  folder/{Name}")]
    [InlineData($"zz6f62b231499ddabb249dc23055b138d78ba313321341cc5550de1d86638a52  {Name}")]
    [InlineData($"0000000000000000000000000000000000000000000000000000000000000000  {Name}")]
    [InlineData($"{Hash}  {Name}\n{OtherHash}  {Name}")]
    public void UnclearChecksumIsNotUsed(string content) => Assert.Null(ChecksumList.Find(content, Name));

    [Theory]
    [InlineData($"{Hash}\n", Hash)]
    [InlineData($"{Hash}  {Name}\n", Hash)]
    [InlineData($"{Hash}\n{OtherHash}\n", null)]
    [InlineData($"{Hash}  other.exe\n", null)]
    public void SingleChecksumFileMayHoldOnlyTheChecksum(string content, string? expected) =>
        Assert.Equal(expected, ChecksumList.FindSingle(content, Name));

    [Fact]
    public async Task VerifiedUpdateIsHandedToTheNewVersion()
    {
        _release.Publish();

        await UpdateAsync();

        Assert.Equal(_release.Program, await File.ReadAllBytesAsync(Staged));
        Assert.Equal([Staged], Downloads);
        var (path, arguments) = Assert.Single(_processes.Started);
        Assert.Equal(Staged, path);
        Assert.Equal(["--apply-update", "--pid", $"{_launcherId}", "--target", Target], arguments);
        Assert.Equal(
            [UpdateStage.Checking, UpdateStage.Downloading, UpdateStage.Verifying, UpdateStage.Restarting],
            _progress.Select(step => step.Stage).Distinct());
        Assert.Equal(new DownloadProgress(_release.Program.Length, _release.Program.Length), _progress.Last(step => step.Stage == UpdateStage.Downloading).Download);
        Assert.Equal([_release.ApiUrl, _release.GetUrl("SHA256SUMS.txt"), _release.DownloadUrl, _release.StorageUrl], _http.Requests);
    }

    [Fact]
    public async Task NewVersionCannotBeChangedWhileItStarts()
    {
        _release.Publish();
        // Linux locks only bind programs that ask for one, so ask there. Windows refuses any writer.
        var share = OperatingSystem.IsWindows() ? FileShare.ReadWrite : FileShare.None;
        Exception? refusal = null;
        _processes.OnStart = (path, _) =>
        {
            refusal = Record.Exception(() => File.Open(path, FileMode.Open, FileAccess.Write, share).Dispose());
            _signal = UpdateSignal.Raise(_launcherId);
        };

        await UpdateAsync();

        Assert.IsAssignableFrom<IOException>(refusal);
    }

    [Fact]
    public async Task RequestsNameOnlyTheLauncher()
    {
        _release.Publish();
        string? agent = null;
        _http.Respond(_release.ApiUrl, request =>
        {
            agent = request.Headers.UserAgent.ToString();
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        await FailAsync();

        Assert.Equal($"LithiumRR-Launcher/{BuildInfo.Version}", agent);
    }

    [Fact]
    public async Task ChecksumFileNextToTheProgramWorksToo()
    {
        _release.Publish(TestArchives.Sha256(_release.Program), checksumsName: $"{Name}.sha256");

        await UpdateAsync();

        Assert.Single(_processes.Started);
    }

    [Fact]
    public async Task ShortProgramNameWorksToo()
    {
        _release.Publish(assetName: "LithiumRR-Launcher.exe");

        await UpdateAsync();

        Assert.Single(_processes.Started);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70)]
    [InlineData(150_000)]
    [InlineData(-1)]
    public async Task OneChangedByteIsRejectedAndDeleted(int position)
    {
        var changed = _release.Program.ToArray();
        changed[position < 0 ? ^1 : position] ^= 1;
        _release.Publish(served: changed);

        var message = await FailAsync();

        Assert.Equal(position == 0 ? LauncherSelfUpdater.NotAProgram : LauncherSelfUpdater.WrongChecksum, message);
        AssertNothingLeft();
    }

    [Fact]
    public async Task ChecksumOfAnotherFileIsRejected()
    {
        _release.Publish($"{OtherHash}  {Name}\n");

        Assert.Equal(LauncherSelfUpdater.WrongChecksum, await FailAsync());
        AssertNothingLeft();
    }

    [Theory]
    [InlineData("")]
    [InlineData($"{Hash}  LithiumGameplay.dll\n")]
    [InlineData("<html>")]
    public async Task MissingChecksumStopsBeforeTheDownload(string checksums)
    {
        _release.Publish(checksums);
        TestPrograms.Write(Staged, "left by an earlier try");

        Assert.Equal(ReleaseFinder.NoChecksum, await FailAsync());

        Assert.DoesNotContain(_release.DownloadUrl, _http.Requests);
        Assert.Empty(_processes.Started);
    }

    [Fact]
    public async Task ReleaseWithoutChecksumFileStopsBeforeTheDownload()
    {
        _release.Publish().PublishAssets((Name, _release.Program.Length));

        Assert.Equal(ReleaseFinder.NoChecksum, await FailAsync());
        AssertNothingLeft();
    }

    [Theory]
    [InlineData("")]
    [InlineData("MZ")]
    [InlineData("<html>not a program, but long enough to hold a whole program header, and then some</html>")]
    public async Task FileThatIsNotAProgramIsRejected(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        _release.Publish($"{TestArchives.Sha256(bytes)}  {Name}", served: bytes);

        Assert.Equal(LauncherSelfUpdater.NotAProgram, await FailAsync());
        AssertNothingLeft();
    }

    [Theory]
    [InlineData(63, 0)]
    [InlineData(200, 0)]
    [InlineData(200, 1000)]
    [InlineData(200, -5)]
    [InlineData(200, 100)]
    public void ProgramNeedsAWholeHeader(int length, int offset)
    {
        var bytes = new byte[length];
        "MZ"u8.CopyTo(bytes);
        BitConverter.GetBytes(offset).AsSpan(0, Math.Min(4, length - 60)).CopyTo(bytes.AsSpan(60));
        var path = Path.Combine(_workspace.Root, "program.exe");
        File.WriteAllBytes(path, bytes);

        Assert.False(UpdateFiles.IsWindowsProgram(path));
    }

    [Fact]
    public async Task DownloadLargerThanTheReleaseSaysIsStopped()
    {
        _release.Publish().PublishAssets((Name, 1000), ("SHA256SUMS.txt", 97));

        Assert.Contains("larger", await FailAsync(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Theory]
    [InlineData("https://evil.test/launcher.exe")]
    [InlineData("http://github.com/launcher.exe")]
    [InlineData("https://user:password@github.com/launcher.exe")]
    public async Task RedirectToAnotherSiteIsRefused(string location)
    {
        _release.Publish();
        _http.Redirect(_release.DownloadUrl, location).Bytes(location, _release.Program);

        Assert.Equal(ReleaseFinder.Untrusted, await FailAsync());

        Assert.DoesNotContain(location, _http.Requests);
        AssertNothingLeft();
    }

    [Fact]
    public async Task EndlessRedirectsStop()
    {
        _release.Publish();
        _http.Redirect(_release.DownloadUrl, _release.DownloadUrl);

        Assert.Equal(ReleaseFinder.Untrusted, await FailAsync());
        AssertNothingLeft();
    }

    [Theory]
    [InlineData("https://evil.test/LithiumRR-Launcher-win-x64.exe")]
    [InlineData("https://github.com/someone-else/Lithium-Launcher/releases/download/v1.3.0/LithiumRR-Launcher-win-x64.exe")]
    [InlineData("https://github.com/Hammerdinnii/Lithium-Launcher/releases/download/v1.0.0/LithiumRR-Launcher-win-x64.exe")]
    [InlineData("")]
    public async Task ReleaseMustPointToItsOwnFiles(string address)
    {
        _release.Publish();
        _http.Json(_release.ApiUrl, $$"""
            {"tag_name":"v1.3.0","assets":[
              {"name":"{{Name}}","size":5,"browser_download_url":"{{address}}"},
              {"name":"SHA256SUMS.txt","size":97,"browser_download_url":"{{_release.GetUrl("SHA256SUMS.txt")}}"}]}
            """);

        Assert.Equal(ReleaseFinder.Untrusted, await FailAsync());
        AssertNothingLeft();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "not on the release page yet")]
    [InlineData(HttpStatusCode.Forbidden, "limiting requests")]
    [InlineData(HttpStatusCode.TooManyRequests, "limiting requests")]
    [InlineData(HttpStatusCode.InternalServerError, "HTTP 500")]
    [InlineData(HttpStatusCode.MovedPermanently, "HTTP 301")]
    public async Task GitHubProblemIsExplained(HttpStatusCode status, string expected)
    {
        _http.Json(_release.ApiUrl, "{}", status);

        Assert.Contains(expected, await FailAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("null")]
    [InlineData("""{"tag_name":"v1.2.0","assets":[]}""")]
    [InlineData("""{"tag_name":"v1.3.0","draft":true,"assets":[]}""")]
    public async Task UnexpectedAnswerIsRefused(string json)
    {
        _http.Json(_release.ApiUrl, json);

        Assert.Contains("does not understand", await FailAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReleaseWithoutALauncherIsExplained()
    {
        _release.PublishAssets(("LithiumGameplay.dll", 5), ("SHA256SUMS.txt", 97));

        Assert.Contains("no Windows launcher", await FailAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OfflineIsExplained() => Assert.Contains("Check your connection", await FailAsync(), StringComparison.Ordinal);

    [Fact]
    public async Task SlowGitHubIsExplained()
    {
        _http.Hang(_release.ApiUrl);

        var error = await Assert.ThrowsAsync<LauncherException>(
            () => new ReleaseFinder(_http.CreateClient(), TimeSpan.FromMilliseconds(50)).FindAsync(new UpdateRequest("1.3.0")));

        Assert.Contains("did not answer in time", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InterruptedDownloadLeavesNothing()
    {
        _release.Publish();
        _http.Respond(_release.StorageUrl, _ => Send(new BrokenStream(_release.Program[..100_000], () => throw new IOException("reset"))));

        Assert.Contains("Check your connection", await FailAsync(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task StalledDownloadStops()
    {
        _release.Publish();
        _http.Respond(_release.StorageUrl, _ => Send(new BrokenStream(_release.Program[..100_000], null)));

        Assert.Contains("stalled", await FailAsync(stall: TimeSpan.FromMilliseconds(100)), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task CancelledDownloadLeavesNothing()
    {
        using var cancellation = new CancellationTokenSource();
        _release.Publish();
        var hadPartialFile = false;
        _http.Respond(_release.StorageUrl, _ => Send(new BrokenStream(_release.Program[..200_000], () =>
        {
            hadPartialFile = File.Exists($"{Staged}.part");
            cancellation.Cancel();
        })));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateUpdater().UpdateAsync(new UpdateRequest("1.3.0"), new Recorder(_progress), cancellation.Token));

        Assert.True(hadPartialFile);
        AssertNothingLeft();
    }

    [Fact]
    public async Task CancelAfterTheCheckDoesNotStartTheNewVersion()
    {
        using var cancellation = new CancellationTokenSource();
        _release.Publish();
        var progress = new Recorder(_progress, step =>
        {
            if (step.Stage == UpdateStage.Verifying)
            {
                cancellation.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateUpdater().UpdateAsync(new UpdateRequest("1.3.0"), progress, cancellation.Token));

        AssertNothingLeft();
    }

    [Fact]
    public async Task ReadOnlyFolderIsFoundBeforeTheDownload()
    {
        _release.Publish();
        _storage.WriteError = new UnauthorizedAccessException();

        Assert.Equal(LauncherSelfUpdater.ReadOnlyFolder, await FailAsync());
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("LithiumRR-Launcher.exe")]
    [InlineData("dotnet.exe")]
    [InlineData("launcher.dll")]
    public async Task OnlyAProgramFileCanBeReplaced(string? name)
    {
        _release.Publish();
        var path = name is "dotnet.exe" or "launcher.dll" ? TestPrograms.Write(Path.Combine(_workspace.Root, name), "host") : name;

        var error = await Assert.ThrowsAsync<LauncherException>(
            () => CreateUpdater(path: path, useTarget: false).UpdateAsync(new UpdateRequest("1.3.0")));

        Assert.Contains("cannot replace itself", error.Message, StringComparison.Ordinal);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task RunningGameStopsTheUpdateBeforeTheDownload()
    {
        _release.Publish();
        _isGameRunning = true;

        Assert.Equal(LauncherSelfUpdater.GameRunning, await FailAsync());
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task GameStartedDuringTheDownloadStopsTheUpdate()
    {
        _release.Publish();
        var progress = new Recorder(_progress, step => _isGameRunning = step.Stage == UpdateStage.Verifying);

        var error = await Assert.ThrowsAsync<LauncherException>(() => CreateUpdater().UpdateAsync(new UpdateRequest("1.3.0"), progress));

        Assert.Equal(LauncherSelfUpdater.GameRunning, error.Message);
        AssertNothingLeft();
    }

    [Fact]
    public async Task FullDiskIsFoundBeforeTheDownload()
    {
        _release.Publish();
        _storage.FreeBytes = _release.Program.Length;

        Assert.Contains("free disk space", await FailAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(_release.DownloadUrl, _http.Requests);
    }

    [Fact]
    public async Task NewVersionThatDoesNotStartChangesNothing()
    {
        _release.Publish();
        _processes.OnStart = (_, process) => process.ExitCode = 0;

        Assert.Contains("did not start", await FailAsync(), StringComparison.Ordinal);
        AssertNothingLeft(started: 1);
    }

    [Fact]
    public async Task NewVersionThatNeverAnswersIsStopped()
    {
        _release.Publish();
        _processes.OnStart = null;

        Assert.Contains("did not start", await FailAsync(), StringComparison.Ordinal);
        Assert.True(_processes.Last!.WasKilled);
        AssertNothingLeft(started: 1);
    }

    [Fact]
    public async Task BlockedNewVersionIsExplained()
    {
        _release.Publish();
        _processes.OnStart = (_, _) => throw new Win32Exception(225);

        Assert.Equal(FileProblem.Blocked, await FailAsync());
        AssertNothingLeft(started: 1);
    }

    [Fact]
    public async Task AddressFromTheServerIsPreferred()
    {
        const string address = "https://play.lithium.test/files/launcher.exe";
        _http.Bytes(address, _release.Program);

        await CreateUpdater().UpdateAsync(Direct(address, TestArchives.Sha256(_release.Program)), new Recorder(_progress));

        Assert.Equal([address], _http.Requests);
        Assert.Single(_processes.Started);
    }

    [Theory]
    [InlineData("https://evil.test/launcher.exe", Hash, ReleaseFinder.Untrusted)]
    [InlineData("http://play.lithium.test/launcher.exe", Hash, ReleaseFinder.Untrusted)]
    [InlineData("not an address", Hash, ReleaseFinder.Untrusted)]
    [InlineData("https://play.lithium.test/launcher.exe", "5C6F62B231499DDABB249DC23055B138D78BA313321341CC5550DE1D86638A52", ReleaseFinder.NoChecksum)]
    [InlineData("https://play.lithium.test/launcher.exe", "5c6f", ReleaseFinder.NoChecksum)]
    public async Task BadAddressFromTheServerIsRefused(string address, string sha256, string expected)
    {
        var error = await Assert.ThrowsAsync<LauncherException>(() => CreateUpdater().UpdateAsync(Direct(address, sha256)));

        Assert.Equal(expected, error.Message);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData("https://play.lithium.test/launcher.exe", null)]
    [InlineData(null, Hash)]
    public async Task HalfAnAnswerFromTheServerMeansGitHub(string? address, string? sha256)
    {
        _release.Publish();

        await CreateUpdater().UpdateAsync(Direct(address, sha256));

        Assert.Equal(_release.ApiUrl, _http.Requests.First());
    }

    [Fact]
    public void ServerConfigCanCarryTheDownload()
    {
        var config = RemoteConfig.Parse(Encoding.UTF8.GetBytes($$"""
            {"readyForPlay":false,"latestLauncherVersion":"1.3.0","launcherDownloadUrl":"https://play.lithium.test/l.exe","launcherSha256":"{{Hash}}"}
            """));

        Assert.Equal(("https://play.lithium.test/l.exe", Hash), (config.LauncherDownloadUrl, config.LauncherSha256));
        Assert.Equal(config, RemoteConfig.Parse(config.ToUtf8Json()));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("\"\"")]
    public void UnusableDownloadFieldsAreIgnored(string value)
    {
        var config = RemoteConfig.Parse(Encoding.UTF8.GetBytes($$"""{"readyForPlay":false,"launcherDownloadUrl":{{value}},"launcherSha256":{{value}}}"""));

        Assert.Null(config.LauncherDownloadUrl);
        Assert.Null(config.LauncherSha256);
    }

    [Fact]
    public void ArgumentsSurviveTheRoundTrip()
    {
        var swap = UpdateArguments.Parse(UpdateArguments.ForSwap(42, Target));
        var cleanup = UpdateArguments.Parse(UpdateArguments.ForCleanup(Staged));
        var failure = UpdateArguments.Parse(UpdateArguments.ForFailure(UpdateFailure.NotReplaced, Staged));

        Assert.Equal(new UpdateArguments { IsSwap = true, ProcessId = 42, Target = Target }, swap);
        Assert.Equal(new UpdateArguments { StagedPath = Staged }, cleanup);
        Assert.Equal(new UpdateArguments { StagedPath = Staged, Failure = UpdateFailure.NotReplaced }, failure);
        Assert.Equal(new UpdateArguments(), UpdateArguments.Parse([]));
    }

    [Theory]
    [InlineData("--pid", "-1")]
    [InlineData("--pid", "0")]
    [InlineData("--pid", "99999999999")]
    [InlineData("--pid", "abc")]
    [InlineData("--update-failed", "1")]
    [InlineData("--update-failed", "<b>Call this number</b>")]
    [InlineData("--pid")]
    [InlineData("--target")]
    [InlineData("--cleanup-update")]
    public void UnusableArgumentsAreIgnored(params string[] arguments) => Assert.Equal(new UpdateArguments(), UpdateArguments.Parse(arguments));

    [Fact]
    public async Task CleanupDeletesTheBackupAndTheStagedFile()
    {
        TestPrograms.Write(Staged, "1.3.0");
        TestPrograms.Write($"{Target}.old", "1.2.0");
        TestPrograms.Write($"{Target}.new", "1.3.0");
        _workspace.Write("app/Updates/LithiumRR-Launcher-1.2.5.exe.part", "left by a crash");
        var own = _workspace.Write("app/Updates/notes.txt", "not ours");

        await CleanUpAsync(Staged);

        Assert.Equal([Path.GetFullPath(own)], Downloads);
        Assert.Equal([Target], Directory.GetFiles(Path.GetDirectoryName(Target)!));
    }

    [Fact]
    public async Task EveryStartRemovesAnOldBackup()
    {
        TestPrograms.Write($"{Target}.old", "1.2.0");

        await CleanUpAsync(null);

        Assert.False(File.Exists($"{Target}.old"));
        Assert.True(File.Exists(Target));
    }

    [Fact]
    public async Task CleanupWaitsForTheOldProcess()
    {
        TestPrograms.Write(Staged, "1.3.0");
        using var locked = new FileStream(Staged, FileMode.Open, FileAccess.Read, FileShare.Read);
        var cleanup = CleanUpAsync(Staged);
        await Task.Delay(100);
        await locked.DisposeAsync();

        await cleanup;

        Assert.Empty(Downloads);
    }

    [Theory]
    [InlineData("app/Updates/../launcher-config.json")]
    [InlineData("app/Updates/../LithiumRR-Launcher-1.3.0.exe")]
    [InlineData("app/Updates/../../game/LithiumRR-Launcher-1.3.0.exe")]
    [InlineData("app/UpdatesEvil/LithiumRR-Launcher-1.3.0.exe")]
    [InlineData("app/Updates/sub/LithiumRR-Launcher-1.3.0.exe")]
    [InlineData("app/Updates/other.exe")]
    [InlineData("app/Updates/LithiumRR-Launcher-1.3.0.exe.txt")]
    [InlineData("app/LithiumRR-Launcher-1.3.0.exe")]
    public async Task CleanupRefusesFilesOutsideTheUpdateFolder(string relative)
    {
        Directory.CreateDirectory(_workspace.Paths.Updates);
        var real = Path.GetFullPath(Path.Combine(_workspace.Root, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(real)!);
        await File.WriteAllTextAsync(real, "keep me");

        await CleanUpAsync(Path.Combine(_workspace.Root, relative));

        Assert.True(File.Exists(real));
        Assert.Contains(_log.Lines, line => line.Contains("was not deleted", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("LithiumRR-Launcher-1.3.0.exe")]
    [InlineData("Updates/LithiumRR-Launcher-1.3.0.exe")]
    [InlineData("")]
    [InlineData("\0")]
    public void RelativeOrBrokenPathsAreRefused(string path) => Assert.Null(UpdateFiles.ResolveStaged(_workspace.Paths, path));

    [Fact]
    public void LinksAreRefused()
    {
        var outside = _workspace.Write("outside.exe", "keep me");
        Directory.CreateDirectory(_workspace.Paths.Updates);
        try
        {
            File.CreateSymbolicLink(Staged, outside);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        Assert.Null(UpdateFiles.ResolveStaged(_workspace.Paths, Staged));
    }

    [Fact]
    public void ReleaseWorkflowPublishesTheNamesTheUpdaterLooksFor()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "LithiumLauncher.sln")))
        {
            folder = folder.Parent!;
        }

        var workflow = File.ReadAllText(Path.Combine(folder.FullName, ".github", "workflows", "release.yml"));

        Assert.Contains($"  ASSET: {BuildInfo.ReleaseAssetName}\n", workflow.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains($"files=(\"release/$ASSET\" release/{ReleaseFinder.ChecksumsName})", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RealProcessesAreStartedAndAwaited()
    {
        var tool = Path.Combine(AppContext.BaseDirectory, TestComponents.FakeToolName);
        var processes = new SystemUpdateProcesses();

        using var process = processes.Start(tool, ["--version"]);

        await AppHarness.WaitForAsync(() => process.ExitCode is not null);
        Assert.False(await processes.WaitForExitAsync(Environment.ProcessId, TimeSpan.FromMilliseconds(50)));
        Assert.True(await processes.WaitForExitAsync(int.MaxValue, TimeSpan.FromMilliseconds(50)));
    }

    public void Dispose()
    {
        _signal?.Dispose();
        _workspace.Dispose();
    }

    private static UpdateRequest Direct(string? address, string? sha256) =>
        new("1.3.0") { DownloadUrl = address, Sha256 = sha256, Server = Server };

    private static HttpResponseMessage Send(Stream content) => new(HttpStatusCode.OK) { Content = new StreamContent(content) };

    private LauncherSelfUpdater CreateUpdater(string current = "1.2.0", string? path = null, bool useTarget = true, TimeSpan? stall = null) =>
        new(_http.CreateClient(), _workspace.Paths, _log, new SelfUpdateOptions
        {
            LauncherPath = useTarget ? Target : path,
            ProcessId = _launcherId,
            CurrentVersion = current,
            IsGameRunning = () => _isGameRunning,
            Storage = _storage,
            Processes = _processes,
            StallTimeout = stall ?? TimeSpan.FromSeconds(20),
            HandoffTimeout = TimeSpan.FromMilliseconds(300)
        });

    private Task UpdateAsync() => CreateUpdater().UpdateAsync(new UpdateRequest("1.3.0"), new Recorder(_progress));

    private async Task<string> FailAsync(TimeSpan? stall = null) =>
        (await Assert.ThrowsAsync<LauncherException>(
            () => CreateUpdater(stall: stall).UpdateAsync(new UpdateRequest("1.3.0"), new Recorder(_progress)))).Message;

    private Task CleanUpAsync(string? staged) =>
        new UpdateCleanup(_workspace.Paths, _log, pause: TimeSpan.FromMilliseconds(20)).RunAsync(Target, staged);

    private void AssertNothingLeft(int started = 0)
    {
        Assert.Empty(Downloads);
        Assert.Equal(started, _processes.Started.Count);
        Assert.Equal(TestPrograms.Create("launcher 1.2.0"), File.ReadAllBytes(Target));
    }

    private sealed class Recorder(List<UpdateProgress> steps, Action<UpdateProgress>? then = null) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value)
        {
            steps.Add(value);
            then?.Invoke(value);
        }
    }

    private sealed class BrokenStream(byte[] content, Action? atEnd) : MemoryStream(content)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position < Length)
            {
                return await base.ReadAsync(buffer, cancellationToken);
            }

            atEnd?.Invoke();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
