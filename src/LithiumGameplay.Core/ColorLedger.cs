namespace LithiumGameplay;

public sealed class ColorLedger
{
    private readonly Dictionary<int, (ThemeColor Original, ThemeColor Themed)> _entries = new();

    public int Count => _entries.Count;

    public void Record(int instance, ThemeColor original, ThemeColor themed)
    {
        if (!original.Matches(themed))
        {
            _entries[instance] = (_entries.TryGetValue(instance, out var known) && known.Themed.Matches(original) ? known.Original : original, themed);
        }
    }

    public ThemeColor? OriginalOf(int instance, ThemeColor current) =>
        _entries.TryGetValue(instance, out var entry) && entry.Themed.Matches(current) ? entry.Original : null;

    public ThemeColor Switch(int instance, MenuColors? theme, ThemeColor before, ThemeColor fromPalette, bool isOwnText)
    {
        if (theme is null)
        {
            return OriginalOf(instance, before) ?? (isOwnText ? before : fromPalette);
        }

        var themed = isOwnText ? theme.Text(before) : fromPalette;
        Record(instance, before, themed);
        return themed;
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
