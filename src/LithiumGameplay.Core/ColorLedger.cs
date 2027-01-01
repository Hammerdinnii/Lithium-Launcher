namespace LithiumGameplay;

public sealed class ColorLedger
{
    private readonly Dictionary<int, (ThemeColor Original, ThemeColor Dark)> _entries = new();

    public int Count => _entries.Count;

    public void Record(int instance, ThemeColor original, ThemeColor dark)
    {
        if (!original.Matches(dark))
        {
            _entries[instance] = (_entries.TryGetValue(instance, out var known) && known.Dark.Matches(original) ? known.Original : original, dark);
        }
    }

    public ThemeColor? OriginalOf(int instance, ThemeColor current) =>
        _entries.TryGetValue(instance, out var entry) && entry.Dark.Matches(current) ? entry.Original : null;

    public ThemeColor Switch(int instance, bool isDark, ThemeColor before, ThemeColor fromPalette, bool isOwnText)
    {
        if (!isDark)
        {
            return OriginalOf(instance, before) ?? (isOwnText ? before : fromPalette);
        }

        var dark = isOwnText ? DarkTheme.Text(before) : fromPalette;
        Record(instance, before, dark);
        return dark;
    }

    public int Prune(Func<int, bool> isAlive)
    {
        var gone = _entries.Keys.Where(instance => !isAlive(instance)).ToArray();
        foreach (var instance in gone)
        {
            _entries.Remove(instance);
        }

        return gone.Length;
    }

    public void Clear() => _entries.Clear();
}
