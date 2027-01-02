namespace LithiumGameplay;

public sealed record RunResult(GamePlace Activity, TimeSpan Time, TimeSpan? Previous, bool IsSaved)
{
    public bool IsBest => PersonalBests.IsBetter(Time, Previous);
}

public sealed class SpeedrunTimer
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(1);

    private readonly PersonalBests _bests;
    private int? _scene;
    private int? _entrance;
    private bool _isTimed;
    private TimeSpan? _left;
    private TimerState _beforeFinish;
    private PersonalBest? _replaced;

    public SpeedrunTimer(MatchTimer clock, PersonalBests bests, bool isOn)
    {
        (Clock, _bests, IsOn) = (clock, bests, isOn);
    }

    public MatchTimer Clock { get; }

    public bool IsOn { get; set; }

    public GamePlace? Place { get; private set; }

    public GamePlace? Activity { get; private set; }

    public RunResult? Result { get; private set; }

    public TimeSpan? Best => Activity is null ? null : _bests.Find(Activity.Id)?.Time;

    public bool CanFinish => Activity is not null && (Result is not null || (_isTimed && Clock.HasTime));

    public bool EnterScene(string? name, int scene)
    {
        if (_scene == scene)
        {
            return false;
        }

        _scene = scene;
        var place = GamePlaces.Find(name);
        if (place.Kind == PlaceKind.Between)
        {
            _left ??= Clock.Elapsed;
            return false;
        }

        var (before, wasThere) = (Place, Place?.IsTimed == true && Place.Id == place.Id);
        Place = place;
        if (place.IsTimed)
        {
            var isNewVisit = !wasThere || (place.IsEntrance && _entrance is not null && _entrance != scene);
            _entrance = place.IsEntrance ? scene : wasThere ? _entrance : null;
            if (isNewVisit)
            {
                (Activity, Result) = (place, null);
                if (IsOn)
                {
                    Clock.Restart();
                }

                _isTimed = Clock.IsRunning;
            }
        }
        else if (before?.IsTimed == true && IsOn && Clock.IsRunning)
        {
            StopWhereLeft();
        }

        _left = null;
        return before?.Id != place.Id;
    }

    public void StartOrStop()
    {
        Result = null;
        _left = null;
        Clock.Toggle();
        _isTimed |= Clock.IsRunning;
    }

    public void Reset()
    {
        Result = null;
        _left = null;
        Clock.Reset();
        if (Place?.IsTimed != true)
        {
            Activity = null;
        }
    }

    public RunResult? FinishOrUndo()
    {
        if (!CanFinish)
        {
            return null;
        }

        if (Result is { } last)
        {
            if (last.IsBest)
            {
                _bests.Put(last.Activity.Id, _replaced);
            }

            Clock.State = _beforeFinish;
            return Result = null;
        }

        _beforeFinish = Clock.State;
        StopWhereLeft();
        var time = new TimeSpan(Clock.Elapsed.Ticks / Step.Ticks * Step.Ticks);
        var (activity, previous) = (Activity!, Best);
        _replaced = _bests.Find(activity.Id);
        var isSaved = PersonalBests.IsBetter(time, previous) && _bests.Set(activity.Id, time);
        return Result = new RunResult(activity, time, previous, isSaved);
    }

    private void StopWhereLeft()
    {
        Clock.Stop();
        if (_left is { } left && left < Clock.Elapsed)
        {
            Clock.State = new TimerState(left, null);
        }
    }
}
