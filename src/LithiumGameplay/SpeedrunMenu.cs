using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace LithiumGameplay;

public sealed class SpeedrunMenu : MonoBehaviour
{
    private const int MaxFailures = 3;

    private static SpeedrunDesk? _desk;
    private static ManualLogSource? _log;

    private readonly PanelSections _sections = new(StaffSection.SpeedrunName);
    private int _failures;

    public SpeedrunMenu(IntPtr pointer)
        : base(pointer)
    {
    }

    internal static void Connect(SpeedrunDesk desk, ManualLogSource log) => (_desk, _log) = (desk, log);

    public void Update() => Guard(() =>
    {
        _desk!.Tick();
        _sections.Show(() => SpeedrunPanels.Build(_desk), _desk.Version, Guard);
    });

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
            if (_failures == MaxFailures)
            {
                _desk.HideLine();
                _sections.Remove();
                _log?.LogWarning($"The speedrun ranks are off until the next start. Best times are still saved. {exception.Message}");
            }
        }
    }
}
