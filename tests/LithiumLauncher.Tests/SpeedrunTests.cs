using System.Text.Json;
using LithiumGameplay;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class SpeedrunTests : IDisposable
{
    private static readonly HudKeys Keys = new("F8", "F9", "F10", "F7", "F6", "F11");

    private readonly TestWorkspace _workspace = new();
    private TimeSpan _now = TimeSpan.FromHours(5);
    private int _scene;

    private string SplitsPath => Path.Combine(_workspace.Root, "LithiumRR", PersonalBests.FileName);

    public void Dispose() => _workspace.Dispose();

    [Theory]
    [InlineData("dormroom2", "Dorm Room", PlaceKind.Hub)]
    [InlineData("reccenter", "Rec Center", PlaceKind.Hub)]
    [InlineData("TitleScreen", "Title screen", PlaceKind.Hub)]
    [InlineData("eventroom", "The Lounge", PlaceKind.Room)]
    [InlineData("Basement", "Maker Room", PlaceKind.Room)]
    [InlineData("Paintball_Dam", "Paintball", PlaceKind.Room)]
    [InlineData("PAINTBALL_castle", "Paintball", PlaceKind.Room)]
    [InlineData("Arena_Hangar3", "Laser Tag", PlaceKind.Room)]
    [InlineData("RecRoyale_Frontier", "Rec Royale", PlaceKind.Room)]
    [InlineData("StuntRunner_Lobby", "Stunt Runner lobby", PlaceKind.Room)]
    [InlineData("StuntRunner_Baseroom", "Stunt Runner base room", PlaceKind.Room)]
    [InlineData("StuntRunner_additive", "Stunt Runner", PlaceKind.Timed)]
    [InlineData("StuntRunner_Course6", "Stunt Runner", PlaceKind.Timed)]
    [InlineData("Quest_additive", "Golden Trophy", PlaceKind.Timed)]
    [InlineData("Quest_Hallway3", "Golden Trophy", PlaceKind.Timed)]
    [InlineData("Quest_Goblin2_Forest1", "Crimson Cauldron", PlaceKind.Timed)]
    [InlineData("Quest_Scifi_Additive", "Rise of Jumbotron", PlaceKind.Timed)]
    [InlineData("Quest_Pirate1_BossArena", "Isle of Lost Skulls", PlaceKind.Timed)]
    [InlineData("Quest_Dracula1_BossRoom", "Crescendo", PlaceKind.Timed)]
    [InlineData("empty", "Loading", PlaceKind.Between)]
    [InlineData("main_root", "Loading", PlaceKind.Between)]
    [InlineData("", "Loading", PlaceKind.Between)]
    [InlineData(null, "Loading", PlaceKind.Between)]
    public void ScenesHaveCleanNames(string? scene, string title, PlaceKind kind)
    {
        var place = GamePlaces.Find(scene);

        Assert.Equal(title, place.Title);
        Assert.Equal(kind, place.Kind);
    }

    [Theory]
    [InlineData("AnimationRecordingStudio", "Animation Recording Studio")]
    [InlineData("some_new-room", "Some new room")]
    [InlineData("Quest_Egypt_Foyer", "Quest Egypt Foyer")]
    [InlineData("a\u202Eb\nc", "Ab c")]
    [InlineData("___", "Unknown room")]
    [InlineData("🎉", "🎉")]
    public void UnknownScenesGetAReadableName(string scene, string title)
    {
        var place = GamePlaces.Find(scene);

        Assert.Equal(title, place.Title);
        Assert.Equal(PlaceKind.Room, place.Kind);
    }

    [Fact]
    public void VeryLongSceneNameFitsTheOverlay() => Assert.InRange(GamePlaces.Find(new string('x', 500)).Title.Length, 1, 30);

    [Fact]
    public void TimerStartsInAQuestAndPausesInTheDorm()
    {
        var run = Start();
        Assert.True(Enter(run, "dormroom2"));
        Assert.False(run.Clock.IsRunning);
        Assert.Null(run.Activity);

        Assert.False(Enter(run, "empty"));
        Assert.True(Enter(run, "Quest_additive"));
        Assert.True(run.Clock.IsRunning);
        Assert.Equal("GoldenTrophy", run.Activity!.Id);

        Pass(60);
        Assert.False(Enter(run, "Quest_Foyer"));
        Assert.False(Enter(run, "Quest_Hallway1"));
        Pass(30);
        Assert.False(Enter(run, "empty"));
        Pass(5);
        Assert.Equal(TimeSpan.FromSeconds(95), run.Clock.Elapsed);

        Assert.True(Enter(run, "dormroom2"));
        Pass(600);
        Assert.False(run.Clock.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(90), run.Clock.Elapsed);
        Assert.Equal("GoldenTrophy", run.Activity!.Id);
        Assert.Null(run.Best);
    }

    [Theory]
    [InlineData("reccenter")]
    [InlineData("TitleScreen")]
    [InlineData("StuntRunner_Lobby")]
    [InlineData("paintball")]
    public void LeavingTheCoursePausesTheTimer(string next)
    {
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Pass(42);

        Enter(run, next);

        Assert.False(run.Clock.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(42), run.Clock.Elapsed);
    }

    [Fact]
    public void TheWayOutIsNotPartOfTheRun()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(40);
        Enter(run, "empty");
        Pass(2);
        Enter(run, "empty");
        Pass(3);
        Enter(run, "reccenter");
        Pass(60);

        var result = run.FinishOrUndo();

        Assert.Equal(TimeSpan.FromSeconds(40), run.Clock.Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(40), result!.Time);
    }

    [Fact]
    public void FinishingInTheLoadingScreenUsesTheTimeBeforeIt()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(40);
        Enter(run, "empty");
        Pass(4);

        Assert.Equal(TimeSpan.FromSeconds(40), run.FinishOrUndo()!.Time);

        Pass(1);
        Assert.Null(run.FinishOrUndo());
        Enter(run, "Quest_Foyer");
        Pass(10);
        Assert.True(run.Clock.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(55), run.Clock.Elapsed);
    }

    [Fact]
    public void LoadingScreenInsideAQuestStaysPartOfTheRun()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(40);
        Enter(run, "empty");
        Pass(5);
        Enter(run, "Quest_Hallway1");
        Pass(10);
        Enter(run, "reccenter");

        Assert.Equal(TimeSpan.FromSeconds(55), run.Clock.Elapsed);
    }

    [Fact]
    public void KeysInTheLoadingScreenWin()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(40);
        Enter(run, "empty");
        run.Reset();
        run.StartOrStop();
        Pass(50);
        Enter(run, "reccenter");

        Assert.Equal(TimeSpan.FromSeconds(50), run.Clock.Elapsed);
    }

    [Fact]
    public void TimerThatWasStoppedBeforeLeavingKeepsItsTime()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(40);
        run.StartOrStop();
        Pass(20);
        Enter(run, "empty");
        Pass(5);
        Enter(run, "reccenter");

        Assert.Equal(TimeSpan.FromSeconds(40), run.Clock.Elapsed);
    }

    [Fact]
    public void ComingBackStartsANewRun()
    {
        var run = Start();
        Enter(run, "Quest_Goblin2_additive");
        Pass(100);
        Enter(run, "reccenter");
        Enter(run, "Quest_Goblin2_additive");
        Pass(3);

        Assert.Equal(TimeSpan.FromSeconds(3), run.Clock.Elapsed);
    }

    [Fact]
    public void GoingStraightToAnotherOrTheSameActivityStartsANewRun()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(100);
        Enter(run, "StuntRunner_additive");
        Pass(4);
        Assert.Equal(TimeSpan.FromSeconds(4), run.Clock.Elapsed);
        Assert.Equal("StuntRunner", run.Activity!.Id);

        Enter(run, "empty");
        Enter(run, "StuntRunner_additive");
        Pass(2);
        Assert.Equal(TimeSpan.FromSeconds(2), run.Clock.Elapsed);
    }

    [Fact]
    public void SameSceneIsNotANewVisit()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(10);

        Assert.False(run.EnterScene("Quest_additive", _scene));
        Assert.Equal(TimeSpan.FromSeconds(10), run.Clock.Elapsed);
    }

    [Fact]
    public void TimerLeavesTheClockAloneWhenItIsOff()
    {
        var run = Start(isOn: false);
        Enter(run, "Quest_additive");
        Assert.False(run.Clock.IsRunning);

        run.StartOrStop();
        Pass(20);
        Enter(run, "dormroom2");
        Assert.True(run.Clock.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(20), run.Clock.Elapsed);
    }

    [Fact]
    public void OldTimeNeverCountsForAnotherActivity()
    {
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Pass(1);
        Enter(run, "reccenter");
        run.IsOn = false;
        Enter(run, "Quest_Scifi_Additive");

        Assert.Equal(TimeSpan.FromSeconds(1), run.Clock.Elapsed);
        Assert.False(run.CanFinish);
        Assert.Null(run.FinishOrUndo());
        Assert.DoesNotContain("F11", Hud(run), StringComparison.Ordinal);

        run.Reset();
        run.StartOrStop();
        Pass(300);
        Assert.Equal(TimeSpan.FromMinutes(5), run.FinishOrUndo()!.Time);
    }

    [Fact]
    public void TimerStartedByHandBeforeTheQuestCounts()
    {
        var run = Start(isOn: false);
        Enter(run, "reccenter");
        run.StartOrStop();
        Pass(10);
        Enter(run, "Quest_additive");
        Pass(60);

        Assert.Equal(TimeSpan.FromSeconds(70), run.FinishOrUndo()!.Time);
    }

    [Fact]
    public void OwnTimerKeepsRunningBetweenOtherRooms()
    {
        var run = Start();
        Enter(run, "paintball");
        run.StartOrStop();
        Pass(20);
        Enter(run, "reccenter");

        Assert.True(run.Clock.IsRunning);
    }

    [Fact]
    public void FirstFinishIsTheBestTimeAndSurvivesARestart()
    {
        var run = Start();
        Enter(run, "Quest_Scifi_Additive");
        Pass(754.3219);

        var result = run.FinishOrUndo();

        Assert.True(result!.IsBest);
        Assert.True(result.IsSaved);
        Assert.Null(result.Previous);
        Assert.Equal(TimeSpan.FromMilliseconds(754321), result.Time);
        Assert.False(run.Clock.IsRunning);
        Assert.Equal(TimeSpan.FromMilliseconds(754321), new PersonalBests(SplitsPath).Find("Jumbotron")!.Time);
    }

    [Theory]
    [InlineData(99.9, true)]
    [InlineData(100, false)]
    [InlineData(100.1, false)]
    public void OnlyAFasterTimeReplacesTheBest(double seconds, bool isBest)
    {
        new PersonalBests(SplitsPath).Set("StuntRunner", TimeSpan.FromSeconds(100));
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Pass(seconds);

        var result = run.FinishOrUndo()!;

        Assert.Equal(isBest, result.IsBest);
        Assert.Equal(isBest, result.IsSaved);
        Assert.Equal(TimeSpan.FromSeconds(100), result.Previous);
        Assert.Equal(TimeSpan.FromSeconds(isBest ? seconds : 100), new PersonalBests(SplitsPath).Find("StuntRunner")!.Time);
    }

    [Fact]
    public void FinishCanBeTakenBack()
    {
        var old = new PersonalBest(TimeSpan.FromSeconds(100), "2026-12-01");
        new PersonalBests(SplitsPath).Put("StuntRunner", old);
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Pass(50);
        run.FinishOrUndo();
        Pass(5);

        Assert.Null(run.FinishOrUndo());

        Assert.Equal(old, new PersonalBests(SplitsPath).Find("StuntRunner"));
        Assert.True(run.Clock.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(55), run.Clock.Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(55), run.FinishOrUndo()!.Time);
    }

    [Fact]
    public void FirstFinishCanBeTakenBackToo()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(50);
        run.FinishOrUndo();
        run.FinishOrUndo();

        Assert.Null(run.Best);
        Assert.Equal(0, new PersonalBests(SplitsPath).Count);
    }

    [Fact]
    public void ThereIsNothingToFinishOutsideAnActivity()
    {
        var run = Start();
        Assert.Null(run.FinishOrUndo());
        Enter(run, "paintball");
        run.StartOrStop();
        Pass(10);

        Assert.False(run.CanFinish);
        Assert.Null(run.FinishOrUndo());
        Assert.False(File.Exists(SplitsPath));
    }

    [Fact]
    public void RunCanBeSavedAfterTheWalkBackToTheRecCenter()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(70);
        Enter(run, "reccenter");
        Pass(70);

        Assert.Equal(TimeSpan.FromSeconds(70), run.FinishOrUndo()!.Time);

        run.Reset();
        Assert.Null(run.Activity);
        Assert.False(run.CanFinish);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\0\0\0\0")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"personalBests":[]}""")]
    public void DamagedFileIsIgnoredAndKeptAsACopy(string content)
    {
        Write(content);
        var bests = new PersonalBests(SplitsPath);
        Assert.Equal(0, bests.Count);
        Assert.Equal(content, File.ReadAllText(SplitsPath));

        Assert.True(bests.Set("StuntRunner", TimeSpan.FromSeconds(30)));

        Assert.Equal(content, File.ReadAllText(SplitsPath + ".bad"));
        Assert.Equal(TimeSpan.FromSeconds(30), new PersonalBests(SplitsPath).Find("StuntRunner")!.Time);
    }

    [Fact]
    public void GoodTimesSurviveNextToBadOnes()
    {
        Write("""
            {"version":1,"personalBests":{
              "GoldenTrophy":{"milliseconds":600000,"setOn":"2026-12-31"},
              "Crescendo":{"milliseconds":700000,"setOn":"yesterday"},
              "A":{"milliseconds":0},"B":{"milliseconds":-5},"C":{"milliseconds":1.5},"D":{"milliseconds":"9"},"E":5,"F":{},"G":{"milliseconds":99999999999},"":{"milliseconds":5}}}
            """);

        var bests = new PersonalBests(SplitsPath);

        Assert.Equal(2, bests.Count);
        Assert.Equal(new PersonalBest(TimeSpan.FromMinutes(10), "2026-12-31"), bests.Find("GoldenTrophy"));
        Assert.Equal(new PersonalBest(TimeSpan.FromSeconds(700), null), bests.Find("Crescendo"));
    }

    [Fact]
    public void HugeFileIsNotRead()
    {
        Write(new string(' ', 300 * 1024) + """{"version":1,"personalBests":{"GoldenTrophy":{"milliseconds":600000}}}""");

        Assert.Equal(0, new PersonalBests(SplitsPath).Count);
    }

    [Fact]
    public void FileHasOnlyActivitiesTimesAndDates()
    {
        var bests = new PersonalBests(SplitsPath, () => new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        bests.Set("StuntRunner", TimeSpan.FromMilliseconds(83450));
        bests.Set("GoldenTrophy", TimeSpan.FromMilliseconds(754321));

        using var json = JsonDocument.Parse(File.ReadAllBytes(SplitsPath));
        Assert.Equal(
            """{"version":1,"personalBests":{"GoldenTrophy":{"milliseconds":754321,"setOn":"2027-01-01"},"StuntRunner":{"milliseconds":83450,"setOn":"2027-01-01"}}}""",
            JsonSerializer.Serialize(json.RootElement));
        Assert.Equal([SplitsPath], Directory.GetFiles(Path.GetDirectoryName(SplitsPath)!));
    }

    [Fact]
    public void TimerWorksWhenTheFileCannotBeWritten()
    {
        Directory.CreateDirectory(SplitsPath);
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(50);

        var result = run.FinishOrUndo()!;

        Assert.True(result.IsBest);
        Assert.False(result.IsSaved);
        Assert.Equal(TimeSpan.FromSeconds(50), run.Best);
        Assert.Contains("could not be saved", Hud(run), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(SplitsPath)!));
    }

    [Fact]
    public void TimerWorksWithoutAFolder()
    {
        var bests = new PersonalBests(null);

        Assert.False(bests.Set("StuntRunner", TimeSpan.FromSeconds(5)));
        Assert.Equal(TimeSpan.FromSeconds(5), bests.Find("StuntRunner")!.Time);
    }

    [Fact]
    public void FileLivesInTheLithiumFolder()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        Assert.Equal(local.Length == 0 ? null : Path.Combine(local, "LithiumRR", "splits.json"), PersonalBests.DefaultPath);
    }

    [Theory]
    [InlineData(0, "00:00.0")]
    [InlineData(59.99, "00:59.9")]
    [InlineData(83.45, "01:23.4")]
    [InlineData(599.99, "09:59.9")]
    [InlineData(600, "10:00.0")]
    [InlineData(3661.25, "1:01:01.2")]
    public void BestTimesHaveTwoDigitMinutes(double seconds, string expected) => Assert.Equal(expected, GameText.LongClock(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void OverlayShowsTheBestTimeNextToTheTimer()
    {
        new PersonalBests(SplitsPath).Set("GoldenTrophy", TimeSpan.FromSeconds(754.3));
        var run = Start();
        Assert.DoesNotContain("PB:", Hud(run), StringComparison.Ordinal);
        Enter(run, "Quest_additive");
        Pass(83.4);

        var text = Hud(run);
        Assert.Contains("1:23.4", text, StringComparison.Ordinal);
        Assert.Contains("PB: 12:34.3   Golden Trophy", text, StringComparison.Ordinal);
        Assert.Contains("F11 finish the run and save your time", text, StringComparison.Ordinal);

        run.FinishOrUndo();
        text = Hud(run);
        Assert.Contains("PB: 01:23.4   Golden Trophy", text, StringComparison.Ordinal);
        Assert.Contains("New best! 11:10.9 faster. F11 again to undo.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayTellsHowFarTheRunWasBehind()
    {
        new PersonalBests(SplitsPath).Set("StuntRunner", TimeSpan.FromSeconds(30));
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Pass(32.5);
        run.FinishOrUndo();

        Assert.Contains("00:02.5 behind your best.", Hud(run), StringComparison.Ordinal);
        Assert.Contains("PB: 00:30.0   Stunt Runner", Hud(run), StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayShowsTheSceneWhenThereIsNothingToTime()
    {
        var run = Start();
        Enter(run, "reccenter");
        Assert.Contains("Scene: Rec Center", Hud(run), StringComparison.Ordinal);

        Enter(run, "Quest_Dracula1_additive");
        Assert.Contains("PB: none yet   Crescendo", Hud(run), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Auto speedrun timer: on   (F6 or click here)")]
    [InlineData(false, "Auto speedrun timer: off   (F6 or click here)")]
    public void OverlayHasASwitchForTheTimer(bool isOn, string expected)
    {
        var lines = HudContent.Build(null, null, Start(isOn), Keys, hasMenuTheme: true);

        Assert.Equal(expected, Assert.Single(lines, line => line.Action == HudAction.AutoTimer).Text);
        Assert.Equal(2, lines.Count(line => line.Tone == HudTone.Switch));
        Assert.All(lines, line => Assert.Equal(line.Tone == HudTone.Switch, line.Action != HudAction.None));
    }

    [Fact]
    public void OverlayShowsTheRankBelowTheResult()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Assert.Contains("The time starts when you are in the room.", Hud(run), StringComparison.Ordinal);
        Pass(90);
        run.FinishOrUndo();

        var lines = HudContent.Build(null, null, run, Keys, hasMenuTheme: true, "PB Saved! Global #3 (Solo)");

        Assert.Equal(HudTone.Accent, Assert.Single(lines, line => line.Text == "PB Saved! Global #3 (Solo)").Tone);
        Assert.DoesNotContain("PB Saved!", Hud(run), StringComparison.Ordinal);
    }

    private static string Hud(SpeedrunTimer run) => string.Join('\n', HudContent.Build(null, null, run, Keys, hasMenuTheme: true).Select(line => line.Text));

    private SpeedrunTimer Start(bool isOn = true) => new(new MatchTimer(() => _now), new PersonalBests(SplitsPath), isOn);

    private bool Enter(SpeedrunTimer run, string scene) => run.EnterScene(scene, ++_scene);

    private void Pass(double seconds) => _now += TimeSpan.FromSeconds(seconds);

    private void Write(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SplitsPath)!);
        File.WriteAllText(SplitsPath, content);
    }
}
