namespace LithiumGameplay;

public readonly record struct TimerState(TimeSpan Saved, TimeSpan? StartedAt);

public sealed class MatchTimer
{
    private readonly Func<TimeSpan> _clock;
    private TimeSpan _saved;
    private TimeSpan? _startedAt;

    public MatchTimer(Func<TimeSpan> clock) => _clock = clock;

    public bool IsRunning => _startedAt is not null;

    public TimeSpan Elapsed => _saved + (_startedAt is { } start ? Later(_clock() - start) : TimeSpan.Zero);

    public bool HasTime => IsRunning || _saved > TimeSpan.Zero;

    public TimerState State
    {
        get => new(_saved, _startedAt);
        set => (_saved, _startedAt) = (value.Saved, value.StartedAt);
    }

    public void Toggle()
    {
        if (IsRunning)
        {
            Stop();
        }
        else
        {
            _startedAt = _clock();
        }
    }

    public void Stop()
    {
        _saved = Elapsed;
        _startedAt = null;
    }

    public void Restart()
    {
        _saved = TimeSpan.Zero;
        _startedAt = _clock();
    }

    public void Reset()
    {
        _saved = TimeSpan.Zero;
        _startedAt = null;
    }

    private static TimeSpan Later(TimeSpan time) => time > TimeSpan.Zero ? time : TimeSpan.Zero;
}
