namespace LithiumGameplay;

// An action with consequences needs the same press twice. A hand that trembles in VR does not count as the second press.
public sealed class ConfirmGuard
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Tremble = TimeSpan.FromMilliseconds(350);

    private (string Button, string Details)? _action;
    private TimeSpan _since;

    public bool Press(string button, string details, TimeSpan now)
    {
        if (_action != (button, details) || !IsWaitingFor(button, now))
        {
            (_action, _since) = ((button, details), now);
            return false;
        }

        if (now - _since < Tremble)
        {
            return false;
        }

        Clear();
        return true;
    }

    public bool IsWaitingFor(string button, TimeSpan now) => _action?.Button == button && now >= _since && now - _since <= Window;

    public bool HasExpired(TimeSpan now) => _action is { } action && !IsWaitingFor(action.Button, now);

    public void Clear() => _action = null;
}
