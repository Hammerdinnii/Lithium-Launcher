namespace LithiumGameplay;

public sealed class MatchTimer
{
    private readonly Func<TimeSpan> _clock;
    private TimeSpan _saved;
    private TimeSpan? _startedAt;

    public MatchTimer(Func<TimeSpan> clock) => _clock = clock;

    public bool IsRunning => _startedAt is not null;

    public TimeSpan Elapsed => _saved + (_startedAt is { } start ? Later(_clock() - start) : TimeSpan.Zero);

    public bool HasTime => IsRunning || _saved > TimeSpan.Zero;

    public void Toggle()
    {
        if (IsRunning)
        {
            _saved = Elapsed;
            _startedAt = null;
        }
        else
        {
            _startedAt = _clock();
        }
    }

    public void Reset()
    {
        _saved = TimeSpan.Zero;
        _startedAt = null;
    }

    private static TimeSpan Later(TimeSpan time) => time > TimeSpan.Zero ? time : TimeSpan.Zero;
}
