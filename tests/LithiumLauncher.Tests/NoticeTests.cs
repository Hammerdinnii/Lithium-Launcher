using System.Text;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Status;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class NoticeTests : IDisposable
{
    private const string Server = "https://play.lithium.test";

    private readonly TestWorkspace _workspace = new();

    [Fact]
    public void OptionalFieldsAreRead()
    {
        var config = Parse("""{"readyForPlay":false,"announcement":"  Double XP\nthis weekend! ","latestLauncherVersion":"v1.2.0","minLauncherVersion":"1.0"}""");

        Assert.Equal("Double XP this weekend!", config.Announcement);
        Assert.Equal("1.2.0", config.LatestLauncherVersion);
        Assert.Equal("1.0.0", config.MinLauncherVersion);
    }

    [Theory]
    [InlineData("""{"readyForPlay":false}""")]
    [InlineData("""{"readyForPlay":false,"announcement":null,"latestLauncherVersion":null,"minLauncherVersion":null}""")]
    [InlineData("""{"readyForPlay":false,"announcement":"","latestLauncherVersion":"","minLauncherVersion":""}""")]
    [InlineData("""{"readyForPlay":false,"announcement":" \n\t ","latestLauncherVersion":"soon","minLauncherVersion":"1"}""")]
    [InlineData("""{"readyForPlay":false,"announcement":5,"latestLauncherVersion":1.2,"minLauncherVersion":{"major":1}}""")]
    [InlineData("""{"readyForPlay":false,"announcement":["a"],"latestLauncherVersion":true,"minLauncherVersion":[]}""")]
    [InlineData("""{"readyForPlay":false,"announcement":"\uD800","latestLauncherVersion":"\uD800"}""")]
    public void MissingOrUnusableFieldsNeverBreakTheConfig(string json)
    {
        var config = Parse(json);

        Assert.Null(config.Announcement);
        Assert.Null(config.LatestLauncherVersion);
        Assert.Null(config.MinLauncherVersion);
    }

    [Fact]
    public void AnnouncementIsShortenedAndStrippedOfTrickCharacters()
    {
        Assert.Equal("abc", PlainText.Clean("a\u202Eb\u200Bc", 10));
        Assert.Equal("ab…", PlainText.Clean("ab🎉🎉", 4));
        var config = Parse($$"""{"readyForPlay":false,"announcement":"{{new string('x', 5000)}}"}""");
        Assert.Equal(500, config.Announcement!.Length);
        Assert.EndsWith("…", config.Announcement, StringComparison.Ordinal);
    }

    [Fact]
    public void BrokenTextInTheStatusAnswerIsSkipped()
    {
        var status = StatusParser.ParseStatus(Encoding.UTF8.GetBytes("""{"online":true,"message":"\uD800","weeklyChallenge":{"title":"\uDC00"}}"""));

        Assert.Equal(ServerState.Online, status.State);
        Assert.Null(status.Message);
        Assert.Null(status.WeeklyChallenge);
    }

    [Theory]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.99.99", "2.0")]
    [InlineData("1.0.0-beta", "1.0.0")]
    [InlineData("1.0.0-alpha", "1.0.0-beta")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-beta", "1.0.0-beta.1")]
    [InlineData("1.0.0-1", "1.0.0-alpha")]
    public void VersionsAreOrdered(string older, string newer)
    {
        Assert.True(Version(older).CompareTo(Version(newer)) < 0);
        Assert.True(Version(newer).CompareTo(Version(older)) > 0);
        Assert.Equal(0, Version(newer).CompareTo(Version(newer)));
        Assert.True(Version(older).CompareTo(null) > 0);
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData(" 1.2 ", "1.2.0")]
    [InlineData("1.2.3-rc.1+build.5", "1.2.3-rc.1")]
    public void VersionsAreNormalized(string text, string expected) => Assert.Equal(expected, Version(text).ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1.2.3.4")]
    [InlineData("99999999999.0")]
    [InlineData("1.0.0-")]
    [InlineData("latest")]
    [InlineData("1.0.0 <script>")]
    public void OtherTextIsNotAVersion(string? text) => Assert.Null(LauncherVersion.TryParse(text));

    [Theory]
    [InlineData("0.1.0", null, null, null, false)]
    [InlineData("0.1.0", "0.1.0", "0.1.0", null, false)]
    [InlineData("0.2.0", "0.1.0", "0.1.0", null, false)]
    [InlineData("0.1.0", "0.2.0", null, "0.2.0", false)]
    [InlineData("0.1.0", "0.3.0", "0.2.0", "0.3.0", true)]
    [InlineData("0.1.0", null, "0.2.0", "0.2.0", true)]
    [InlineData("0.1.0", "0.1.0", "0.2.0", "0.2.0", true)]
    [InlineData("0.1.0", "0.2.0", "0.1.0", "0.2.0", false)]
    [InlineData("unknown", "0.2.0", "0.2.0", null, false)]
    public void UpdateAdviceFollowsTheServer(string current, string? latest, string? minimum, string? expected, bool required)
    {
        var advice = UpdateAdvice.Find(current, latest, minimum);

        Assert.Equal(expected, advice?.Version);
        Assert.Equal(required, advice?.IsRequired ?? false);
    }

    [Fact]
    public async Task VersionsAreKeptForLaterButAnnouncementsAreNot()
    {
        var http = new StubHttpHandler().Json(
            $"{Server}/launcher/config.json",
            """{"readyForPlay":false,"announcement":"Tonight only","latestLauncherVersion":"1.2.0"}""");
        var source = new RemoteConfigSource(http.CreateClient(), _workspace.Paths, new RecordingLog());

        var fetched = await source.FetchAsync(Server);
        var cached = source.LoadCached(Server);

        Assert.Equal("Tonight only", fetched!.Announcement);
        Assert.Null(cached!.Announcement);
        Assert.Equal("1.2.0", cached.LatestLauncherVersion);
        Assert.DoesNotContain("Tonight", File.ReadAllText(_workspace.Paths.RemoteConfigCache), StringComparison.Ordinal);
    }

    [Fact]
    public void CacheFromAnOlderLauncherStillWorks()
    {
        _workspace.Write("app/server-config.json", """{"Server":"SERVER","Config":{"readyForPlay":false,"photon":{"realtimeAppId":"","voiceAppId":"","chatAppId":""}}}""".Replace("SERVER", Server, StringComparison.Ordinal));

        var cached = new RemoteConfigSource(new StubHttpHandler().CreateClient(), _workspace.Paths, new RecordingLog()).LoadCached(Server);

        Assert.NotNull(cached);
        Assert.Null(cached.LatestLauncherVersion);
    }

    [Fact]
    public void DismissedNoticesAreRememberedWithoutTheirText()
    {
        new DismissedNotices(_workspace.Paths).Add("announcement:Hello");

        var reloaded = new DismissedNotices(_workspace.Paths);

        Assert.True(reloaded.Contains("announcement:Hello"));
        Assert.False(reloaded.Contains("announcement:Hello again"));
        Assert.DoesNotContain("Hello", File.ReadAllText(_workspace.Paths.DismissedNotices), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[null,5]")]
    public void DamagedNoticeFileIsReplaced(string content)
    {
        _workspace.Write("app/dismissed-notices.json", content);
        var notices = new DismissedNotices(_workspace.Paths);

        notices.Add("one");

        Assert.True(new DismissedNotices(_workspace.Paths).Contains("one"));
    }

    [Fact]
    public void OnlyRecentDismissalsAreKept()
    {
        var notices = new DismissedNotices(_workspace.Paths);
        for (var index = 0; index < 30; index++)
        {
            notices.Add($"notice {index}");
        }

        Assert.False(notices.Contains("notice 9"));
        Assert.True(notices.Contains("notice 10"));
    }

    public void Dispose() => _workspace.Dispose();

    private static RemoteConfig Parse(string json) => RemoteConfig.Parse(Encoding.UTF8.GetBytes(json));

    private static LauncherVersion Version(string text) => LauncherVersion.TryParse(text)!;
}
