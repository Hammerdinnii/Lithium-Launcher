using System.IO.Compression;
using System.Text;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Diagnostics;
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
        PhotonAppIds = [TestComponents.PhotonRealtime, TestComponents.PhotonVoice, TestComponents.PhotonChat]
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
        { "proxy http://proxyuser:proxypass@proxy.test", "proxypass" }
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
    [InlineData("System.NullReferenceException: Object reference not set to an instance of an object")]
    [InlineData("   at LithiumLauncher.Core.Install.InstallPipeline.RunAsync()")]
    public void UsefulLogLinesSurvive(string line) => Assert.Equal(line, new Redactor(Context).Redact(line).Text);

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

        var bundle = await ExportAsync();

        Assert.Matches(@"LithiumRR-Support-\d{8}-\d{6}\.zip$", bundle.FilePath);
        using var archive = ZipFile.OpenRead(bundle.FilePath);
        Assert.Equal(
            ["BepInEx/LogOutput.log", "launcher/launcher-20261228.log", "summary.json"],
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

    private Task<SupportBundle> ExportAsync() => new SupportBundleExporter(_workspace.Paths).ExportAsync(
        TestComponents.Config(_workspace.GameDirectory),
        null,
        Path.Combine(_workspace.Root, "out"),
        Context);
}
