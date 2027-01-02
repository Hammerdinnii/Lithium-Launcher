namespace LithiumGameplay;

public sealed record RunResult(GamePlace Activity, TimeSpan Time, TimeSpan? Previous, bool IsSaved)
{
    public bool IsBest => PersonalBests.IsBetter(Time, Previous);

    public RunProof? Proof { get; init; }

    public bool IsHandTimed { get; init; }
}

public sealed class SpeedrunTimer
{
    public static readonly TimeSpan LongestBlackScreen = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LongestFadeOut = TimeSpan.FromSeconds(8);

    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(1);

    private readonly PersonalBests _bests;
    private readonly Func<DateTimeOffset> _now;
    private int? _scene;
    private int? _entrance;
    private bool _isTimed;
    private bool _isBetween;
    private bool _awaitsPlayer;
    private TimeSpan? _left;
    private TimeSpan? _leaving;
    private string? _loadStamp;
    private DateTimeOffset? _startedAt;
    private int _players;
    private TimerState _beforeFinish;
    private PersonalBest? _replaced;

    public SpeedrunTimer(MatchTimer clock, PersonalBests bests, bool isOn, Func<DateTimeOffset>? now = null)
    {
        (Clock, _bests, IsOn, _now) = (clock, bests, isOn, now ?? (() => DateTimeOffset.UtcNow));
    }

    public MatchTimer Clock { get; }

    public bool IsOn { get; set; }

    public GamePlace? Place { get; private set; }

    public GamePlace? Activity { get; private set; }

    public RunResult? Result { get; private set; }

    public bool IsStarting => _awaitsPlayer && Clock.Elapsed <= LongestBlackScreen;

    public TimeSpan? BlackScreen { get; private set; }

    public TimeSpan? FadeOut { get; private set; }

    public TimeSpan? Best => Activity is null ? null : _bests.Find(Activity.Id)?.Time;

    public bool CanFinish => Activity is not null && (Result is not null || (_isTimed && Clock.HasTime));

    private TimeSpan? Left => _left ?? (_leaving is { } leaving && Clock.Elapsed - leaving <= LongestFadeOut ? leaving : null);

    public bool EnterScene(string? name, int scene)
    {
        if (_scene == scene)
        {
            return false;
        }

        _scene = scene;
        _loadStamp = null;
        var place = GamePlaces.Find(name);
        _isBetween = place.Kind == PlaceKind.Between;
        if (_isBetween)
        {
            if (_left is null)
            {
                _left = Left ?? Clock.Elapsed;
                FadeOut = Clock.Elapsed - _left;
            }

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
                StartVisit(place);
            }
        }
        else if (before?.IsTimed == true && Clock.IsRunning)
        {
            Leave();
        }

        (_left, _leaving) = (null, null);
        return before?.Id != place.Id;
    }

    public void Observe(RunSigns signs)
    {
        if (_isBetween || Place?.IsTimed != true)
        {
            return;
        }

        _players = Math.Max(_players, signs.Players);
        if (_loadStamp is not null && _loadStamp != signs.LoadStamp)
        {
            _leaving = Clock.Elapsed;
        }

        _loadStamp = signs.LoadStamp;
        if (IsStarting && signs.IsPlayerHere)
        {
            (_startedAt, _leaving, BlackScreen, _awaitsPlayer) = (_now(), null, Clock.Elapsed, false);
            Clock.Restart();
        }
    }

    public void StartOrStop()
    {
        if (!Clock.IsRunning)
        {
            _startedAt = null;
        }

        TakeOver();
        Clock.Toggle();
        _isTimed |= Clock.IsRunning;
    }

    public void Reset()
    {
        _startedAt = null;
        TakeOver();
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

        _awaitsPlayer = false;
        _beforeFinish = Clock.State;
        StopWhereLeft();
        var time = new TimeSpan(Clock.Elapsed.Ticks / Step.Ticks * Step.Ticks);
        var (activity, previous) = (Activity!, Best);
        _replaced = _bests.Find(activity.Id);
        var isSaved = PersonalBests.IsBetter(time, previous) && _bests.Set(activity.Id, time);
        return Result = new RunResult(activity, time, previous, isSaved)
        {
            Proof = _startedAt is { } start && SquadCategory.Of(_players) is { } category ? new RunProof(start, start + time, category) : null,
            IsHandTimed = _startedAt is null
        };
    }

    private void StartVisit(GamePlace place)
    {
        (Activity, Result, BlackScreen, FadeOut, _startedAt, _players) = (place, null, null, null, null, 0);
        if (IsOn)
        {
            Clock.Restart();
            _startedAt = _now();
        }

        _awaitsPlayer = IsOn;
        _isTimed = Clock.IsRunning;
    }

    private void Leave()
    {
        _awaitsPlayer = false;
        if (IsOn)
        {
            StopWhereLeft();
        }
        else
        {
            _startedAt = null;
        }
    }

    private void TakeOver() => (Result, _left, _leaving, _awaitsPlayer) = (null, null, null, false);

    private void StopWhereLeft()
    {
        Clock.Stop();
        if (Left is { } left && left < Clock.Elapsed)
        {
            Clock.State = new TimerState(left, null);
        }
    }
}
