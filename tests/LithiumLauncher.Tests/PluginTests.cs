using System.Net;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Plugins;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class PluginTests : IDisposable
{
    private const string Server = "https://play.lithium.test";
    private const string Release = "https://github.com/Hammerdinnii/Lithium-Launcher/releases/download/v1.1.0/LithiumGameplay.dll";
    private const string Asset = "https://release-assets.githubusercontent.com/asset/1";

    private static readonly byte[] Library = Encoding.UTF8.GetBytes("gameplay 1.1.0");
    private static readonly string Hash = TestArchives.Sha256(Library);
    private static readonly Uri ServerUri = new($"{Server}/");

    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly StubHttpHandler _http = new();

    private string PluginFolder => Path.Combine(_workspace.GameDirectory, "BepInEx", "plugins");

    private string Installed => Path.Combine(PluginFolder, "LithiumGameplay.dll");

    [Fact]
    public void ValidEntryIsRead()
    {
        var plugin = Assert.Single(Parse(Entry(required: "true")));

        Assert.Equal(new ServerPlugin("LithiumGameplay", "1.1.0", new Uri(Release), Hash, Required: true, Enabled: true), plugin);
        Assert.Equal("BepInEx/plugins/LithiumGameplay.dll", plugin.RelativePath);
    }

    [Fact]
    public void MissingFlagsMeanOptionalAndEnabled()
    {
        var plugin = Assert.Single(Parse($$"""[{"id":"A","version":"1.0.0-beta.1","downloadUrl":"{{Release}}","sha256":"{{Hash}}","notes":"new field"}]"""));

        Assert.False(plugin.Required);
        Assert.True(plugin.Enabled);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("\"LithiumGameplay\"")]
    [InlineData("5")]
    public void AnythingButAListMeansNoPlugins(string json) => Assert.Empty(Parse(json));

    [Fact]
    public void ServerWithoutTheFieldHasNoPlugins()
    {
        Assert.Empty(RemoteConfig.Parse(Encoding.UTF8.GetBytes("""{"readyForPlay":false}""")).Plugins);
        Assert.Empty(RemoteConfig.Parse(Encoding.UTF8.GetBytes("""{"readyForPlay":false,"plugins":null}""")).Plugins);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../RecNetPlugin")]
    [InlineData("..\\\\evil")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    [InlineData("name with spaces")]
    [InlineData("line\\n")]
    [InlineData("RecNetPlugin")]
    [InlineData("recnetplugin")]
    [InlineData("nul")]
    [InlineData("COM1.x")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void UnsafeIdsAreRejected(string id) => AssertRejected(Entry(id: id));

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1.0")]
    [InlineData("v1.0.0")]
    [InlineData("1.0.0.0")]
    [InlineData("1.0.0 ")]
    [InlineData("latest")]
    public void OtherVersionsAreRejected(string version) => AssertRejected(Entry(version: version));

    [Theory]
    [InlineData("http://github.com/a/b/releases/download/v1/x.dll")]
    [InlineData("https://github.com.evil.test/x.dll")]
    [InlineData("https://evil.test/github.com/x.dll")]
    [InlineData("https://gist.github.com/x.dll")]
    [InlineData("https://raw.githubusercontent.com/a/b/main/x.dll")]
    [InlineData("https://release-assets.githubusercontent.com/x.dll")]
    [InlineData("https://github.com:8443/x.dll")]
    [InlineData("https://user:secret@github.com/x.dll")]
    [InlineData("https://github.com@evil.test/x.dll")]
    [InlineData("https://other.lithium.test/x.dll")]
    [InlineData("file:///C:/x.dll")]
    [InlineData("ftp://github.com/x.dll")]
    [InlineData("//github.com/x.dll")]
    [InlineData("x.dll")]
    [InlineData("")]
    public void OtherAddressesAreRejected(string url) => AssertRejected(Entry(url: url));

    [Theory]
    [InlineData(Release)]
    [InlineData("https://objects.githubusercontent.com/a/b")]
    [InlineData("https://play.lithium.test/files/LithiumGameplay.dll")]
    [InlineData("https://PLAY.lithium.test/files/LithiumGameplay.dll")]
    public void TrustedAddressesAreAccepted(string url) => Assert.Single(Parse(Entry(url: url)));

    [Fact]
    public void ServerAddressIsOnlyTrustedForItsOwnList() =>
        Assert.Empty(ServerPluginList.Parse(Json($"[{EntryObject(url: $"{Server}/x.dll")}]"), null));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789")]
    public void OtherChecksumsAreRejected(string sha256) => AssertRejected(Entry(sha256: sha256));

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("\"text\"")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"id":5,"version":1,"downloadUrl":true,"sha256":null}""")]
    [InlineData("""{"id":"\uD800"}""")]
    public void BrokenEntryNeverHidesAGoodOne(string broken)
    {
        var plugins = Parse($"[{broken},{EntryObject()}]");

        Assert.Equal("LithiumGameplay", Assert.Single(plugins).Id);
        Assert.Equal(1, plugins.Rejected);
    }

    [Theory]
    [InlineData("\"yes\"", "true")]
    [InlineData("true", "1")]
    [InlineData("null", "true")]
    public void FlagsMustBeTrueOrFalse(string required, string enabled) => AssertRejected(Entry(required: required, enabled: enabled));

    [Fact]
    public void RepeatedNamesAndLongListsAreCut()
    {
        Assert.Equal(1, Parse($"[{EntryObject()},{EntryObject(id: "lithiumgameplay")}]").Rejected);

        var many = Parse($"[{string.Join(',', Enumerable.Range(0, 25).Select(index => EntryObject(id: $"Plugin{index}")))}]");
        Assert.Equal(20, many.Count);
        Assert.Equal(5, many.Rejected);
    }

    [Fact]
    public async Task ListIsKeptWithTheServerConfig()
    {
        var url = $"{Server}/launcher/config.json";
        var source = new RemoteConfigSource(_http.Json(url, $$"""{"readyForPlay":false,"plugins":{{Entry()}}}""").CreateClient(), _workspace.Paths, _log);

        var fetched = await source.FetchAsync(Server);
        var written = File.GetLastWriteTimeUtc(_workspace.Paths.RemoteConfigCache);
        await source.FetchAsync(Server);

        Assert.Single(fetched!.Plugins);
        Assert.Equal(fetched, source.LoadCached(Server));
        Assert.Equal(written, File.GetLastWriteTimeUtc(_workspace.Paths.RemoteConfigCache));
        Assert.NotEqual(fetched, fetched with { Plugins = ServerPluginList.Empty });
    }

    [Fact]
    public async Task EmptyListTouchesNothing()
    {
        Write(Installed, "put here by the player");

        Assert.Empty(await SyncAsync("[]"));

        Assert.Equal("put here by the player", File.ReadAllText(Installed));
        Assert.Empty(_http.Requests);
        Assert.False(File.Exists(InstallReceipt.GetPath(_workspace.GameDirectory)));
    }

    [Fact]
    public async Task MissingPluginIsInstalledAndRemembered()
    {
        _http.Bytes(Release, Library);

        Assert.Empty(await SyncAsync(Entry()));

        AssertInstalled();
        Assert.Equal(["LithiumGameplay"], InstallReceipt.Read(_workspace.GameDirectory)!.Plugins);
    }

    [Fact]
    public async Task VerifiedPluginNeedsNoDownload()
    {
        Directory.CreateDirectory(PluginFolder);
        File.WriteAllBytes(Installed, Library);

        Assert.Empty(await SyncAsync(Entry(required: "true")));

        Assert.Empty(_http.Requests);
        AssertInstalled();
    }

    [Fact]
    public async Task ChangedPluginIsReplaced()
    {
        Write(Installed, "older version");
        _http.Bytes(Release, Library);

        Assert.Empty(await SyncAsync(Entry()));

        AssertInstalled();
    }

    [Fact]
    public async Task GitHubDownloadIsFollowedToItsFileServer()
    {
        _http.Redirect(Release, Asset).Bytes(Asset, Library);

        Assert.Empty(await SyncAsync(Entry(required: "true")));

        AssertInstalled();
    }

    [Theory]
    [InlineData("https://evil.test/x.dll")]
    [InlineData("http://github.com/x.dll")]
    [InlineData("https://raw.githubusercontent.com/x.dll")]
    public async Task RedirectToAnotherSiteIsRefused(string location)
    {
        _http.Redirect(Release, location).Bytes(location, Library);

        var error = await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(required: "true")));

        Assert.Contains("does not trust", error.Message, StringComparison.Ordinal);
        Assert.Equal([Release], _http.Requests);
        AssertNothingInstalled();
    }

    [Fact]
    public async Task ServerCannotSendTheLauncherToGitHubsFileServer()
    {
        var url = $"{Server}/x.dll";
        _http.Redirect(url, Asset).Bytes(Asset, Library);

        await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(url: url, required: "true")));

        AssertNothingInstalled();
    }

    [Fact]
    public async Task EndlessRedirectsAreGivenUpOn()
    {
        _http.Redirect(Release, Release);

        await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(required: "true")));

        Assert.Equal(4, _http.Requests.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TamperedDownloadNeverReachesTheGame(bool required)
    {
        Write(Path.Combine(PluginFolder, "RecNetPlugin.dll"), "redirector");
        _http.Bytes(Release, Encoding.UTF8.GetBytes("gameplay 1.1.0 with malware"));

        if (required)
        {
            var error = await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(required: "true")));
            Assert.Equal(Hash, Assert.IsType<ComponentIntegrityException>(error.InnerException).Expected);
        }
        else
        {
            Assert.Equal(["LithiumGameplay"], await SyncAsync(Entry()));
        }

        AssertNothingInstalled();
        Assert.Equal("redirector", File.ReadAllText(Path.Combine(PluginFolder, "RecNetPlugin.dll")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnverifiedPluginIsMovedOutWhenItCannotBeReplaced(bool required)
    {
        Write(Installed, "changed by something else");

        if (required)
        {
            await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(required: "true")));
        }
        else
        {
            Assert.Equal(["LithiumGameplay"], await SyncAsync(Entry()));
        }

        AssertNothingInstalled();
        Assert.Equal("changed by something else", File.ReadAllText(Path.Combine(_workspace.Paths.RemovedPlugins, "LithiumGameplay.dll.removed")));
    }

    [Fact]
    public async Task SlowOversizedAndMissingDownloadsAreRejected()
    {
        _http.Hang(Release);
        var slow = new PluginInstaller(_http.CreateClient(), _workspace.Paths, _log, TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAsync<LauncherException>(() => slow.SyncAsync(_workspace.GameDirectory, Parse(Entry(required: "true")), true, ServerUri));

        _http.Bytes(Release, new byte[PluginInstaller.MaxBytes + 1]);
        Assert.Contains("larger", (await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(required: "true")))).Message, StringComparison.Ordinal);

        _http.Bytes(Release, [], HttpStatusCode.NotFound);
        Assert.Contains("HTTP 404", (await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry(required: "true")))).Message, StringComparison.Ordinal);
        AssertNothingInstalled();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("off")]
    public async Task ServerCanSwitchAPluginOff(string next)
    {
        _http.Bytes(Release, Library);
        await SyncAsync(Entry());
        AssertInstalled();

        await SyncAsync(next == "off" ? Entry(enabled: "false") : next);

        AssertNothingInstalled();
        Assert.Empty(InstallReceipt.Read(_workspace.GameDirectory)!.Plugins);
        Assert.True(File.Exists(Path.Combine(_workspace.Paths.RemovedPlugins, "LithiumGameplay.dll.removed")));
    }

    [Fact]
    public async Task PlayerCanDeclineOptionalButNotRequiredPlugins()
    {
        _http.Bytes(Release, Library);
        await SyncAsync(Entry());

        Assert.Empty(await SyncAsync(Entry(), includeOptional: false));
        AssertNothingInstalled();

        Assert.Empty(await SyncAsync(Entry(required: "true"), includeOptional: false));
        AssertInstalled();
    }

    [Fact]
    public async Task ChangedReceiptCannotRemoveOtherFiles()
    {
        Write(Path.Combine(PluginFolder, "RecNetPlugin.dll"), "redirector");
        Write(Path.Combine(_workspace.GameDirectory, "BepInEx", "core.dll"), "core");
        InstallReceipt.RecordPlugins(_workspace.GameDirectory, ["RecNetPlugin", "../core"]);

        await SyncAsync("[]");

        Assert.True(File.Exists(Path.Combine(PluginFolder, "RecNetPlugin.dll")));
        Assert.True(File.Exists(Path.Combine(_workspace.GameDirectory, "BepInEx", "core.dll")));
    }

    [Fact]
    public async Task LockedUnverifiedPluginStopsTheLaunch()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Write(Installed, "in use");
        await using var open = new FileStream(Installed, FileMode.Open, FileAccess.Read, FileShare.Read);

        var error = await Assert.ThrowsAsync<LauncherException>(() => SyncAsync(Entry()));

        Assert.Contains(FileProblem.InUse, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellingStopsTheDownload()
    {
        _http.Hang(Release);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Installer().SyncAsync(_workspace.GameDirectory, Parse(Entry()), true, ServerUri, cancelled.Token));

        AssertNothingInstalled();
    }

    public void Dispose() => _workspace.Dispose();

    private static string Entry(
        string id = "LithiumGameplay",
        string version = "1.1.0",
        string url = Release,
        string? sha256 = null,
        string required = "false",
        string enabled = "true") => $"[{EntryObject(id, version, url, sha256, required, enabled)}]";

    private static string EntryObject(
        string id = "LithiumGameplay",
        string version = "1.1.0",
        string url = Release,
        string? sha256 = null,
        string required = "false",
        string enabled = "true") =>
        $$"""{"id":"{{id}}","version":"{{version}}","downloadUrl":"{{url}}","sha256":"{{sha256 ?? Hash}}","required":{{required}},"enabled":{{enabled}}}""";

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    private static ServerPluginList Parse(string json) => ServerPluginList.Parse(Json(json), ServerUri);

    private static void AssertRejected(string json)
    {
        var plugins = Parse(json);
        Assert.Empty(plugins);
        Assert.Equal(1, plugins.Rejected);
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private PluginInstaller Installer() => new(_http.CreateClient(), _workspace.Paths, _log);

    private Task<IReadOnlyList<string>> SyncAsync(string json, bool includeOptional = true) =>
        Installer().SyncAsync(_workspace.GameDirectory, Parse(json), includeOptional, ServerUri);

    private void AssertInstalled()
    {
        Assert.Equal(Library, File.ReadAllBytes(Installed));
        Assert.Empty(Directory.EnumerateFiles(PluginFolder, "*.partial"));
    }

    private void AssertNothingInstalled()
    {
        Assert.False(File.Exists(Installed));
        Assert.True(!Directory.Exists(PluginFolder) || !Directory.EnumerateFiles(PluginFolder, "*.partial").Any());
    }
}
