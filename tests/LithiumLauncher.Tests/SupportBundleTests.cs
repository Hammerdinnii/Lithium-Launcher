using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Platform;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class SupportBundleTests : IDisposable
{
    private const string Jwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c";
    private const string UserName = "Marta Quill";
    private const string Machine = "QUILL-DESKTOP";

    private static readonly string Ticket = string.Concat(Enumerable.Repeat("1400AF3C9B", 30));

    private static readonly RedactionContext Context = new()
    {
        UserName = UserName,
        MachineName = Machine,
        HomeDirectory = @"C:\Users\Marta Quill",
        PhotonAppIds = [TestComponents.PhotonRealtime, TestComponents.PhotonVoice, TestComponents.PhotonChat],
        SteamNames = ["quill_plays", "Captain Quill"],
        ServerAddresses = ["https://community.quill-server.test"]
    };

    private readonly TestWorkspace _workspace = new();

    public static TheoryData<string, string> SensitiveLines => new()
    {
        { $"token {Jwt} accepted", Jwt },
        { "Authorization: Bearer abc123DEF456ghi789", "abc123DEF456ghi789" },
        { "authorization = Basic dXNlcjpwYXNz", "dXNlcjpwYXNz" },
        { "{\"Authorization\":\"Bearer abc123DEF456\"}", "abc123DEF456" },
        { "Set-Cookie: session=s3ss10nvalue; Path=/", "s3ss10nvalue" },
        { "X-Auth-Token: 9f8e7d6c5b", "9f8e7d6c5b" },
        { "GET https://play.lithium.test/connect?access_token=opaque-value-1&x=1", "opaque-value-1" },
        { "grant_type=password&password=hunter2&username=quillfan", "hunter2" },
        { "grant_type=password&password=hunter2&username=quillfan", "quillfan" },
        { "{\"refresh_token\":\"opaque.value/2\",\"expires\":3600}", "opaque.value/2" },
        { "{\\\"refresh_token\\\":\\\"opaque-escaped\\\"}", "opaque-escaped" },
        { "{\"password\": \"with spaces, and; symbols\"}", "with spaces" },
        { "AuthTicket: shortticket99", "shortticket99" },
        { "client_secret='quoted-secret'", "quoted-secret" },
        { $"Steam session ticket {Ticket}", Ticket },
        { "ticket bytes 14-00-00-00-AF-3C-9B-11-22-33-44-55-66-77-88-99-AA-BB-CC-DD-EE-FF-00-11-22-33", "AF-3C-9B-11" },
        { "SteamID64 76561198012345678 connected", "76561198012345678" },
        { "steam://profile/76561198012345678", "76561198012345678" },
        { "legacy STEAM_0:1:26039975 joined", "STEAM_0:1:26039975" },
        { "account [U:1:52079951] joined", "52079951" },
        { "platformId=9988776655", "9988776655" },
        { "deviceId: 0a1b2c3d4e", "0a1b2c3d4e" },
        { $"App Id Realtime = {TestComponents.PhotonRealtime}", TestComponents.PhotonRealtime },
        { $"photon connecting with {TestComponents.PhotonVoice.ToUpperInvariant()}", TestComponents.PhotonVoice },
        { $"photon raw {TestComponents.PhotonChat.Replace("-", "", StringComparison.Ordinal)}", TestComponents.PhotonChat.Replace("-", "", StringComparison.Ordinal) },
        { "unknown photon app 77777777-aaaa-4bbb-8ccc-888888888888", "77777777-aaaa" },
        { @"Loading C:\Users\Marta Quill\AppData\Local\LithiumRR\Game\winhttp.dll", "Marta" },
        { @"Loading c:/users/Marta Quill/AppData/Local", "Marta" },
        { @"{""path"":""C:\\Users\\Marta Quill\\AppData""}", "Marta" },
        { @"Loading D:\Users\someone.else\Games", "someone.else" },
        { @"Short path C:\Users\MARTAQ~1\AppData\Local\Temp", "MARTAQ~1" },
        { "Loading /home/marta/.local/share", "marta" },
        { "Hello marta quill", "marta quill" },
        { $"Host {Machine} ready", Machine },
        { "Contact marta@quill.test please", "marta@quill.test" },
        { "code sent to the email at m***a@quill.test", "quill.test" },
        { "peer 203.0.113.77:5055 connected", "203.0.113.77" },
        { "peer 2001:db8:85a3:0:0:8a2e:370:7334 connected", "8a2e:370" },
        { "code=C%3A%5CUsers%5CMarta%20Quill%5CAppData%5CLocal", "Marta" },
        { "file:///C:/Users/Marta%20Quill/AppData/Local/LithiumRR", "Marta" },
        { "opened D%3A%5CUsers%5Csomeone.else%5CGames", "someone.else" },
        { "query ?name=Marta+Quill&x=1", "Marta" },
        { @"Wine path Z:\home\wineuser\game", "wineuser" },
        { @"Saved to E:\OneDrive - Quill Widgets Ltd\Desktop\bundle.zip", "Quill Widgets" },
        { "contact marta%40quill.test", "quill.test" },
        { "body=%7B%22Ticket%22%3A%2214000000AF3C%22%7D", "14000000AF3C" },
        { "body=%7B%22password%22%3A%20%22two%20words%22%2C%22x%22%3A1%7D", "words" },
        { "body=%7B%5C%22password%5C%22%3A%5C%22hunter2%5C%22%7D", "hunter2" },
        { "body=%7B%22password%22%3A%22hunter%5C%22two%22%7D", "two" },
        { "body=%257B%2522refresh_token%2522%253A%2522opaque-twice%2522%257D", "opaque-twice" },
        { "next=%2Flogin%3Fpassword%3Dit%27s%20zebra%26x%3D1", "zebra" },
        { "grant_type=cached_login&platform_auth=shortvalue7&x=1", "shortvalue7" },
        { "body=%7B%22password%22%3A%22it%27s%20zebra%22%7D", "zebra" },
        { "next=%2Flogin%3Fpassword%3Dkey%2526zebra%26x%3D1", "zebra" },
        { "next=%2Flogin%3Fpassword%3D%2522key%2522zebra%26x%3D1", "zebra" },
        { "body=%7B%5Cu0022password%5Cu0022%3A%5Cu0022hunter2%5Cu0022%7D", "hunter2" },
        { @"{""inner"":""{\u0022password\u0022:\u0022two words\u0022}""}", "words" },
        { @"{""password"":""hunter\""zebra"",""x"":1}", "zebra" },
        { "{\"password\":\"cut off zebra", "zebra" },
        { "Logged in as quill_plays", "quill_plays" },
        { "Welcome back, Captain Quill!", "Captain Quill" },
        { "GET https://community.quill-server.test/launcher/config.json", "quill-server" },
        { "redirect=https%3A%2F%2Fcommunity.quill-server.test%2Fapi", "quill-server" },
        { "resolved api.community.quill-server.test", "quill-server" },
        { "[QUILL-DESKTOP] joined", Machine },
        { $"{{\"Server\":\"https://community.quill-server.test\",\"Config\":{{\"readyForPlay\":true,\"photon\":{{\"realtimeAppId\":\"{TestComponents.PhotonRealtime}\"}}}}}}", TestComponents.PhotonRealtime },
        { "proxy http://proxyuser:proxypass@proxy.test", "proxypass" },
        { "[Info   :RecNet Plugin] [DUID-PROBE] SET RL_LastLoadedRoomName = \"@QuillFan's Dorm\"", "QuillFan" },
        { "[Info   :RecNet Plugin] [DUID-PROBE] get RECENT_PLAYERS_PREF_2_play.test = \"[{\"id\":77,\"nick\":\"ZebraFriend\"}]\"", "ZebraFriend" },
        { "[Info   :RecNet Plugin] [DUID-PROBE] get LoginLockTokenV2 = \"{\"Platform\":0,\"PlatformId\":\"9988776655\",\"LockToken\":\"zebra-lock\"}\"", "Platform\"" },
        { "Joined @QuillFan's Dorm", "QuillFan" },
        { "GET /rooms?name=%40QuillFan%27s%20Dorm", "QuillFan" },
        { "{\"displayName\":\"Quill Fan\",\"level\":3}", "Quill Fan" }
    };

    [Theory]
    [MemberData(nameof(SensitiveLines))]
    public void SensitiveValuesAreRemoved(string line, string secret)
    {
        var redactor = new Redactor(Context);

        var result = redactor.Redact(line);

        Assert.DoesNotContain(secret, result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(result.Counts);
        Assert.True(redactor.IsClean(result.Text));
    }

    [Theory]
    [InlineData("[Info   :   BepInEx] BepInEx 6.0.0-be.785 - SyntheticGame")]
    [InlineData("[Info   :   BepInEx] Loaded plugin RecNet Plugin 1.0.0")]
    [InlineData("Assembly version 6.0.0.0 and Il2CppInterop 1.5.3.0")]
    [InlineData("2026-12-28 10:11:12.345Z INFO setup GameFiles: Checking")]
    [InlineData("Expected 41c9e9f0df54b3ad02e67a11726756e5c73283bd7c2e1b04acfa5ae4c2ed3767")]
    [InlineData("Listening on 127.0.0.1")]
    [InlineData("[Info   :RecNet Plugin] [DUID-PROBE] DEL WAS_PLAYER_SPAWNED = \"<deleted>\"")]
    [InlineData("[Info   :RecNet Plugin] [DUID-PROBE] get pending_room_stats = \"\"")]
    [InlineData("GET /rooms?filter=%23community%20rooms%3A%22new%22&page=2")]
    [InlineData("System.NullReferenceException: Object reference not set to an instance of an object")]
    [InlineData("   at LithiumLauncher.Core.Install.InstallPipeline.RunAsync()")]
    public void UsefulLogLinesSurvive(string line) => Assert.Equal(line, new Redactor(Context).Redact(line).Text);

    [Theory]
    [InlineData("User", @"C:\Users\User\AppData\Local\LithiumRR", @"[HOME]\AppData\Local\LithiumRR")]
    [InlineData("User", "Hello User, the user folder is ready", "Hello [USER], the [USER] folder is ready")]
    [InlineData("Home", @"D:\Users\Home\Games", @"D:\Users\[USER]\Games")]
    [InlineData("Token", "Token 76561198012345678", "[USER] [STEAM-ID]")]
    public void CommonWordsAsUserNamesDoNotSpoilTheLog(string userName, string line, string expected)
    {
        var redactor = new Redactor(new RedactionContext { UserName = userName, HomeDirectory = $@"C:\Users\{userName}" });

        Assert.Equal(expected, redactor.Redact(line).Text);
    }

    [Fact]
    public void NamesOutsideTheEnglishAlphabetAreRemovedInEveryForm()
    {
        var redactor = new Redactor(new RedactionContext { UserName = "Zoë Šimková", HomeDirectory = @"C:\Users\Zoë Šimková" });
        string[] lines =
        [
            @"C:\Users\Zoë Šimková\game",
            "name Zoë Šimková",
            "name Zo%C3%AB%20%C5%A0imkov%C3%A1",
            @"{""name"":""Zo\u00EB \u0160imkov\u00E1""}"
        ];

        Assert.All(lines, line => Assert.DoesNotContain("imkov", redactor.Redact(line).Text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ManyLinesKeepTheirOrderAndTheirCounts()
    {
        var text = string.Join('\n', Enumerable.Range(0, 5000).Select(index => $"line {index} for quill_plays"));

        var result = new Redactor(Context).Redact(text);

        Assert.Equal(string.Join('\n', Enumerable.Range(0, 5000).Select(index => $"line {index} for [STEAM-NAME]")), result.Text);
        Assert.Equal(5000, result.Counts["names"]);
    }

    [Fact]
    public void ExtremelyLongLinesAreWithheld()
    {
        var result = new Redactor(Context).Redact(new string('a', 100_000));

        Assert.Equal("[LINE-WITHHELD]", result.Text);
    }

    [Fact]
    public async Task ExportedZipContainsNoSensitiveValues()
    {
        var everything = string.Join('\n', SensitiveLines.Select(row => (string)row[0]));
        _workspace.Write("app/logs/launcher-20261228.log", everything + "\nlauncher marker");
        _workspace.Write("game/BepInEx/LogOutput.log", everything + "\ngame marker");
        _workspace.Write("game/BepInEx/LogOutput.previous.log", everything);
        _workspace.Write("game/BepInEx/ErrorLog.log", everything);
        _workspace.Write("game/preloader_20261228_101112_123.log", everything);
        _workspace.Write("app/server-config.json", everything);
        _workspace.Write("app/launcher-config.json", everything);

        var bundle = await ExportAsync(everything);

        Assert.Matches(@"LithiumRR-Support-\d{8}-\d{6}\.zip$", bundle.FilePath);
        using var archive = ZipFile.OpenRead(bundle.FilePath);
        Assert.Equal(
            [
                "BepInEx/ErrorLog.log",
                "BepInEx/LogOutput.log",
                "BepInEx/LogOutput.previous.log",
                "BepInEx/preloader_20261228_101112_123.log",
                "launcher/launcher-20261228.log",
                "summary.json"
            ],
            archive.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));
        Assert.Contains("launcher marker", Read(archive, "launcher/launcher-20261228.log"), StringComparison.Ordinal);
        Assert.Contains("game marker", Read(archive, "BepInEx/LogOutput.log"), StringComparison.Ordinal);
        foreach (var entry in archive.Entries)
        {
            var text = Read(archive, entry.FullName);
            Assert.All(SensitiveLines, row => Assert.DoesNotContain((string)row[1], text, StringComparison.OrdinalIgnoreCase));
        }

        var raw = Encoding.Latin1.GetString(await File.ReadAllBytesAsync(bundle.FilePath));
        Assert.DoesNotContain("Marta", raw, StringComparison.OrdinalIgnoreCase);
        Assert.True(bundle.Redactions["tokens"] >= 2);
    }

    [Fact]
    public async Task SummaryDescribesTheLastSession()
    {
        var bundle = await ExportAsync("Closed for Marta Quill");

        using var archive = ZipFile.OpenRead(bundle.FilePath);
        using var summary = JsonDocument.Parse(Read(archive, "summary.json"));
        var session = summary.RootElement.GetProperty("LastSession");
        Assert.Equal(-1073741819, session.GetProperty("ExitCode").GetInt32());
        Assert.Equal(4, session.GetProperty("Seconds").GetInt32());
        Assert.Equal("Crashed", session.GetProperty("Problem").GetString());
        Assert.Equal("Closed for [USER]", session.GetProperty("Message").GetString());
    }

    [Theory]
    [InlineData("AppId 2b7e1516-28ae-4d2a-abf7-158809cf4f3c", "AppId [PHOTON-KEY]")]
    [InlineData("AppId 2b7e1516...", "AppId [PHOTON-KEY]...")]
    [InlineData("AppId 2B7E1516-28ae-****", "AppId [PHOTON-KEY]****")]
    [InlineData("using \"2b7e151628ae\"", "using \"[PHOTON-KEY]\"")]
    [InlineData("offset a2b7e1516", "offset a2b7e1516")]
    public void ShortenedPhotonKeysAreRemovedToo(string line, string expected)
    {
        var redactor = new Redactor(new RedactionContext { PhotonAppIds = ["2b7e1516-28ae-4d2a-abf7-158809cf4f3c"] });

        Assert.Equal(expected, redactor.Redact(line).Text);
    }

    [Fact]
    public async Task SummaryStaysReadableWhateverWasRemoved()
    {
        _workspace.Write("app/logs/launcher-20261228.log", string.Join('\n', SensitiveLines.Select(row => (string)row[0])));

        var bundle = await ExportAsync();

        using var archive = ZipFile.OpenRead(bundle.FilePath);
        using var summary = JsonDocument.Parse(Read(archive, "summary.json"));
        Assert.Equal(
            bundle.Redactions,
            summary.RootElement.GetProperty("Removed").EnumerateArray().ToDictionary(
                item => item.GetProperty("What").GetString()!,
                item => item.GetProperty("Count").GetInt32()));
    }

    [Fact]
    public void SteamNamesComeFromTheSteamAppAndAreOnlyRead()
    {
        var registry = new StubRegistry()
            .Set(@"HKEY_CURRENT_USER\Software\Valve\Steam", "AutoLoginUser", "quill_plays")
            .Set(@"HKEY_CURRENT_USER\Software\Valve\Steam", "LastGameNameUsed", " Captain Quill ");

        Assert.Equal(["quill_plays", "Captain Quill"], SteamNames.Find(registry));
        Assert.Empty(SteamNames.Find(new StubRegistry()));
    }

    [Fact]
    public async Task ExportWorksWithoutAnyLogs()
    {
        var bundle = await ExportAsync();

        Assert.Equal(["summary.json"], bundle.Files);
    }

    [Fact]
    public async Task ExportCanReadALogTheGameStillHasOpen()
    {
        var path = _workspace.Write("game/BepInEx/LogOutput.log", "still open");
        await using var held = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);

        Assert.Contains("BepInEx/LogOutput.log", (await ExportAsync()).Files);
    }

    [Fact]
    public async Task HugeLogsAreTrimmedToTheirMostRecentPart()
    {
        var log = new StringBuilder("oldest line\n");
        for (var index = 0; index < 90_000; index++)
        {
            log.Append("[Info   :   BepInEx] routine message number ").Append(index).Append(" with padding\n");
        }

        log.Append("newest line");
        _workspace.Write("game/BepInEx/LogOutput.log", log.ToString());

        var bundle = await ExportAsync();

        using var archive = ZipFile.OpenRead(bundle.FilePath);
        var text = Read(archive, "BepInEx/LogOutput.log");
        Assert.EndsWith("newest line", text, StringComparison.Ordinal);
        Assert.DoesNotContain("oldest line", text, StringComparison.Ordinal);
    }

    [Fact]
    public void LauncherLogIsRedactedBeforeItReachesTheDisk()
    {
        var redactor = new Redactor(Context);
        var log = new FileLauncherLog(_workspace.Paths, () => redactor);

        log.Error($"failed for 76561198012345678 with {Jwt}", new LauncherException(@"C:\Users\Marta Quill\file"));

        var written = File.ReadAllText(Assert.Single(Directory.GetFiles(_workspace.Paths.LogsDirectory)));
        Assert.Contains("failed for [STEAM-ID]", written, StringComparison.Ordinal);
        Assert.DoesNotContain("Marta", written, StringComparison.Ordinal);
        Assert.DoesNotContain(Jwt, written, StringComparison.Ordinal);
    }

    public void Dispose() => _workspace.Dispose();

    private static string Read(ZipArchive archive, string name)
    {
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    private Task<SupportBundle> ExportAsync(string problem = "It closed.") => new SupportBundleExporter(_workspace.Paths).ExportAsync(
        new SupportBundleRequest(TestComponents.Config(_workspace.GameDirectory), Context)
        {
            LastSession = new GameSessionSummary(-1073741819, 4, LaunchMode.Screen, new GameProblem(GameProblemKind.Crashed, "Closed", problem))
        },
        Path.Combine(_workspace.Root, "out"));
}
