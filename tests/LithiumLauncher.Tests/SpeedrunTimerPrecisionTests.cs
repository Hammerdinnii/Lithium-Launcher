using LithiumGameplay;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class SpeedrunTimerPrecisionTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly TestWorkspace _workspace = new();
    private readonly TimeSpan _began = TimeSpan.FromHours(5);
    private TimeSpan _now = TimeSpan.FromHours(5);
    private int _scene;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public void TheBlackScreenAtTheStartDoesNotCount()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 4.5, isHere: false);
        Assert.True(run.IsStarting);

        Watch(run, 0.05);
        Assert.False(run.IsStarting);
        Assert.InRange(run.BlackScreen!.Value.TotalSeconds, 4.5, 4.7);
        Watch(run, 100);

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 99.9, 100.1);
    }

    [Fact]
    public void TheBlackScreenDoesNotCountWhenTheQuestChangesItsSceneDuringIt()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 2, isHere: false);
        Enter(run, "Quest_Foyer");
        Watch(run, 2.5, isHere: false);
        Watch(run, 60);

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 59.9, 60.1);
    }

    [Fact]
    public void WithoutAnySignTheTimeCountsFromTheScene()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Pass(70);
        Enter(run, "empty");
        Pass(5);
        Enter(run, "reccenter");

        var result = run.FinishOrUndo()!;

        Assert.Equal(TimeSpan.FromSeconds(70), result.Time);
        Assert.True(result.IsSaved);
        Assert.Null(result.Proof);
        Assert.False(result.IsHandTimed);
        Assert.Null(run.BlackScreen);
    }

    [Fact]
    public void AVeryLateSignNoLongerMovesTheStart()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, SpeedrunTimer.LongestBlackScreen.TotalSeconds + 1, isHere: false);
        Assert.False(run.IsStarting);
        Watch(run, 60);

        Assert.Null(run.BlackScreen);
        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 90.9, 91.1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.05)]
    public void APlayerWhoIsThereAtOnceLosesNothing(double delay)
    {
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Pass(delay);
        Watch(run, 30);

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 29.9, 30.1);
    }

    [Fact]
    public void TheFadeOutDoesNotCount()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 100);
        Watch(run, 2, stamp: "leaving");
        Enter(run, "empty");
        Pass(3);
        Enter(run, "reccenter");

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 99.9, 100.1);
        Assert.InRange(run.FadeOut!.Value.TotalSeconds, 1.9, 2.1);
    }

    [Fact]
    public void FinishingDuringTheFadeOutUsesTheTimeBeforeIt()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 100);
        Watch(run, 1, stamp: "leaving");

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 99.9, 100.1);
    }

    [Fact]
    public void ALoadInsideTheQuestStaysPartOfTheRun()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 50);
        Watch(run, 2, stamp: "next part");
        Enter(run, "empty");
        Pass(3);
        Enter(run, "Quest_Hallway1");
        Watch(run, 45, stamp: "next part");

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 99.9, 100.1);
    }

    [Fact]
    public void ASignWithoutLeavingIsForgotten()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 50);
        Watch(run, SpeedrunTimer.LongestFadeOut.TotalSeconds + 12, stamp: "something else");
        Enter(run, "empty");
        Enter(run, "reccenter");

        Assert.InRange(run.FinishOrUndo()!.Time.TotalSeconds, 69.9, 70.1);
    }

    [Fact]
    public void SignsFromTheLoadingSceneOrAnotherRoomAreIgnored()
    {
        var run = Start();
        run.Observe(new RunSigns(true, 9, "a"));
        Enter(run, "reccenter");
        Watch(run, 5, players: 9);
        Enter(run, "Quest_additive");
        Watch(run, 60);
        Enter(run, "empty");
        run.Observe(new RunSigns(true, 9, "b"));
        Enter(run, "reccenter");
        Watch(run, 5, players: 9);

        Assert.Equal(SquadCategory.Solo, run.FinishOrUndo()!.Proof!.Category);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "solo")]
    [InlineData(2, "duo")]
    [InlineData(3, "trio")]
    [InlineData(4, "squad")]
    [InlineData(8, "squad")]
    public void TheNumberOfPlayersDecidesTheCategory(int players, string? category)
    {
        Assert.Equal(category, SquadCategory.Of(players));

        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 60, players: players);

        Assert.Equal(category, run.FinishOrUndo()!.Proof?.Category);
    }

    [Fact]
    public void AFriendWhoLeftBeforeTheEndStillCounts()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 60, players: 2);
        Watch(run, 60, players: 1);

        Assert.Equal(SquadCategory.Duo, run.FinishOrUndo()!.Proof!.Category);
    }

    [Fact]
    public void TheNextRunCountsItsPlayersAgain()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 60, players: 4);
        Enter(run, "reccenter");
        Enter(run, "Quest_additive");
        Watch(run, 60);

        Assert.Equal(SquadCategory.Solo, run.FinishOrUndo()!.Proof!.Category);
    }

    [Fact]
    public void TheProofCoversExactlyTheRun()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 4, isHere: false);
        Watch(run, 90);
        Enter(run, "empty");
        Enter(run, "reccenter");
        Pass(40);

        var result = run.FinishOrUndo()!;

        Assert.InRange((result.Proof!.StartedAt - Noon).TotalSeconds, 4, 4.2);
        Assert.Equal(result.Time, result.Proof.FinishedAt - result.Proof.StartedAt);
    }

    [Fact]
    public void StoppingByHandAtTheFinishLineIsStillAnAutoTimerRun()
    {
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Watch(run, 60);
        run.StartOrStop();
        Watch(run, 10);

        var result = run.FinishOrUndo()!;

        Assert.InRange(result.Time.TotalSeconds, 59.9, 60.1);
        Assert.False(result.IsHandTimed);
        Assert.NotNull(result.Proof);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARunWithAPauseOrAnOwnStartHasNoProof(bool isPause)
    {
        var run = Start();
        Enter(run, "StuntRunner_additive");
        Watch(run, 30);
        if (isPause)
        {
            run.StartOrStop();
            Watch(run, 10);
        }
        else
        {
            run.Reset();
        }

        run.StartOrStop();
        Watch(run, 30);

        var result = run.FinishOrUndo()!;

        Assert.True(result.IsSaved);
        Assert.True(result.IsHandTimed);
        Assert.Null(result.Proof);
    }

    [Fact]
    public void SwitchingTheAutoTimerOffDuringTheRunLeavesNoProof()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 60);
        run.IsOn = false;
        Enter(run, "reccenter");
        Pass(60);

        var result = run.FinishOrUndo()!;

        Assert.InRange(result.Time.TotalSeconds, 119.9, 120.1);
        Assert.Null(result.Proof);
    }

    [Fact]
    public void TakingTheResultBackKeepsTheRunWhole()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 60);
        run.FinishOrUndo();
        Watch(run, 5);
        run.FinishOrUndo();
        Watch(run, 5);

        var result = run.FinishOrUndo()!;

        Assert.InRange(result.Time.TotalSeconds, 69.8, 70.2);
        Assert.Equal(result.Time, result.Proof!.FinishedAt - result.Proof.StartedAt);
    }

    [Fact]
    public void KeysDuringTheBlackScreenWin()
    {
        var run = Start();
        Enter(run, "Quest_additive");
        Watch(run, 2, isHere: false);
        run.Reset();
        Watch(run, 10);

        Assert.False(run.Clock.HasTime);
        Assert.Null(run.BlackScreen);
    }

    private SpeedrunTimer Start() => new(new MatchTimer(() => _now), new PersonalBests(Path.Combine(_workspace.Root, "LithiumRR", PersonalBests.FileName)), isOn: true, () => Noon + (_now - _began));

    private void Enter(SpeedrunTimer run, string scene) => run.EnterScene(scene, ++_scene);

    private void Pass(double seconds) => _now += TimeSpan.FromSeconds(seconds);

    private void Watch(SpeedrunTimer run, double seconds, bool isHere = true, int players = 1, string stamp = "here")
    {
        for (var step = 0; step < Math.Round(seconds / 0.05); step++)
        {
            run.Observe(new RunSigns(isHere, players, stamp));
            Pass(0.05);
        }
    }
}
