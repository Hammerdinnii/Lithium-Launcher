namespace LithiumGameplay;

// The players a staff member can choose from: the newest finds first, earlier ones behind them.
public sealed class StaffTargets
{
    public const int MaxTargets = 40;
    private const int MaxName = 64;

    private List<StaffTarget> _targets = new();
    private int _index;

    public StaffTarget? Chosen => _index < _targets.Count ? _targets[_index] : null;

    public int Count => _targets.Count;

    public int Position => _targets.Count == 0 ? 0 : _index + 1;

    public static string? CleanName(string? name)
    {
        var text = name?.Trim().TrimStart('@');
        return text is { Length: > 0 and <= MaxName } && !text.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)) ? text : null;
    }

    public void Add(IEnumerable<StaffTarget> found)
    {
        var added = found.ToList();
        if (added.Count == 0)
        {
            return;
        }

        _targets = added.Concat(_targets).DistinctBy(target => target.Username.ToUpperInvariant()).Take(MaxTargets).ToList();
        _index = 0;
    }

    public void Move(int steps)
    {
        if (_targets.Count > 0)
        {
            _index = ((_index + steps) % _targets.Count + _targets.Count) % _targets.Count;
        }
    }

    public void Clear() => (_targets, _index) = (new List<StaffTarget>(), 0);
}
