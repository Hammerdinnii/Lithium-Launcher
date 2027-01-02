using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace LithiumGameplay;

// Puts the staff panels into the watch while the server says that this login belongs to a moderator or an admin.
// For everybody else it adds nothing, listens to no key and writes nothing into the log.
public sealed class StaffMenu : MonoBehaviour
{
    private const int MaxFailures = 3;

    private static StaffDesk? _desk;
    private static ManualLogSource? _log;

    private readonly List<StaffSection> _sections = new();
    private DevOverlay? _overlay;
    private int _shownAccess;
    private int _shownVersion;
    private int _failures;

    public StaffMenu(IntPtr pointer)
        : base(pointer)
    {
    }

    internal static void Connect(StaffDesk desk, ManualLogSource log) => (_desk, _log) = (desk, log);

    public void Update() => Guard(Follow);

    public void OnDestroy() => _desk?.SignOut();

    [HideFromIl2Cpp]
    private void Follow()
    {
        var desk = _desk!;
        desk.Tick();
        if (_shownAccess != desk.State.AccessVersion)
        {
            _shownAccess = desk.State.AccessVersion;
            RemoveSections();
            if (desk.State.Role != StaffRole.Player)
            {
                _log?.LogInfo($"Staff tools are ready in Settings > Misc: {desk.State.Role}.");
            }
        }

        if (desk.State.Role == StaffRole.Player)
        {
            return;
        }

        ShowOverlay(desk.HasDiagnostics);
        ShowSections(desk);
    }

    [HideFromIl2Cpp]
    private void ShowSections(StaffDesk desk)
    {
        _sections.RemoveAll(section => !section.IsAlive);
        foreach (var page in MenuTheme.Pages)
        {
            if (page.IsAlive && !_sections.Exists(section => section.IsOn(page)))
            {
                _sections.Add(StaffSection.Build(page, StaffPanels.Build(desk), Guard));
            }
        }

        var isNews = _shownVersion != desk.Version;
        _shownVersion = desk.Version;
        foreach (var section in _sections)
        {
            section.RefreshIf(isNews);
        }
    }

    [HideFromIl2Cpp]
    private void RemoveSections()
    {
        _sections.Clear();
        MenuTheme.Pages.ForEach(StaffSection.RemoveFrom);
        ShowOverlay(false);
    }

    [HideFromIl2Cpp]
    private void ShowOverlay(bool isWanted)
    {
        if (isWanted == _overlay is not null)
        {
            return;
        }

        if (isWanted)
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<DevOverlay>())
            {
                ClassInjector.RegisterTypeInIl2Cpp<DevOverlay>();
            }

            _overlay = gameObject.AddComponent<DevOverlay>();
            _overlay.Show(_desk!.DescribeDiagnostics, Guard);
        }
        else
        {
            Destroy(_overlay);
            _overlay = null;
        }
    }

    [HideFromIl2Cpp]
    private void Guard(Action action)
    {
        if (_failures >= MaxFailures || _desk is null)
        {
            return;
        }

        try
        {
            action();
        }
        catch (Exception exception)
        {
            _failures++;
            if (_desk.State.Role != StaffRole.Player)
            {
                _log?.LogWarning($"The staff tools {(_failures < MaxFailures ? "had a problem" : "are off until the next start")}: {exception.Message}");
            }

            if (_failures >= MaxFailures)
            {
                _desk.SignOut();
                RemoveSections();
            }
        }
    }
}
