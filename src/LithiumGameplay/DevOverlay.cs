using System.Diagnostics;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace LithiumGameplay;

// Exists only while an admin has it switched on.
public sealed class DevOverlay : MonoBehaviour
{
    private const double Interval = 0.5;
    private const float Width = 420f;
    private const float Margin = 14f;
    private const float LineHeight = 22f;
    private const float Top = 0.26f;

    private readonly Stopwatch _sinceRead = Stopwatch.StartNew();
    private Func<IReadOnlyList<string>> _read = Array.Empty<string>;
    private Action<Action> _guard = _ => { };
    private IReadOnlyList<string> _lines = Array.Empty<string>();
    private GUIStyle? _style;

    public DevOverlay(IntPtr pointer)
        : base(pointer)
    {
    }

    [HideFromIl2Cpp]
    internal void Show(Func<IReadOnlyList<string>> read, Action<Action> guard) => (_read, _guard, _lines) = (read, guard, read());

    public void OnGUI()
    {
        if (Event.current.type == EventType.Repaint)
        {
            _guard(Draw);
        }
    }

    [HideFromIl2Cpp]
    private void Draw()
    {
        if (_sinceRead.Elapsed.TotalSeconds >= Interval)
        {
            _sinceRead.Restart();
            _lines = _read();
        }

        if (_lines.Count == 0)
        {
            return;
        }

        var before = (GUI.matrix, GUI.color);
        var scale = Math.Max(1f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var (left, top) = (Margin, Screen.height / scale * Top);
        Hud.Fill(new Rect(left, top, Width, _lines.Count * LineHeight + Margin), Hud.Background);
        _style ??= new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, fontSize = 14 };
        GUI.color = Color.white;
        foreach (var line in _lines)
        {
            GUI.Label(new Rect(left + Margin, top + Margin * 0.5f, Width - Margin * 2f, LineHeight), line, _style);
            top += LineHeight;
        }

        (GUI.matrix, GUI.color) = before;
    }
}
