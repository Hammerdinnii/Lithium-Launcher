namespace LithiumGameplay;

internal sealed class PanelSections
{
    private readonly string _name;
    private readonly List<StaffSection> _sections = new();
    private int _shownVersion;

    public PanelSections(string name) => _name = name;

    public void Show(Func<IReadOnlyList<StaffPanel>> describe, int version, Action<Action> guard)
    {
        _sections.RemoveAll(section => !section.IsAlive);
        foreach (var page in MenuTheme.Pages)
        {
            if (page.IsAlive && !_sections.Exists(section => section.IsOn(page)))
            {
                _sections.Add(StaffSection.Build(_name, page, describe(), guard));
            }
        }

        var isNews = _shownVersion != version;
        _shownVersion = version;
        foreach (var section in _sections)
        {
            section.RefreshIf(isNews);
        }
    }

    public void Remove()
    {
        _sections.Clear();
        MenuTheme.Pages.ForEach(page => StaffSection.RemoveFrom(page, _name));
    }
}
