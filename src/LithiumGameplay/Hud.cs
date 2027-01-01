using System.Diagnostics;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace LithiumGameplay;

public sealed class Hud : MonoBehaviour
{
    private const int MaxFailures = 3;
    private const float RoomInterval = 2f;
    private const float Width = 360f;
    private const float Margin = 14f;
    private const float RowHeight = 21f;
    private const float ClockHeight = 32f;
    private const float SwitchHeight = 30f;

    private static readonly Stopwatch Time = Stopwatch.StartNew();
    private static readonly Color Background = new(0.05f, 0.06f, 0.08f, 0.86f);
    private static readonly Color Button = new(0.2f, 0.22f, 0.27f, 0.95f);
    private static readonly Color Brand = new(0.92f, 0.23f, 0.36f, 1f);

    private static HudSettings? _settings;
    private static Func<GameplayConfig?>? _config;
    private static ManualLogSource? _log;

    private readonly MatchTimer _timer = new(() => Time.Elapsed);
    private readonly RoomTracker _rooms = new();
    private GUIStyle? _style;
    private double _nextRoomCheck;
    private bool _isVisible;
    private int _failures;

    public Hud(IntPtr pointer)
        : base(pointer)
    {
    }

    internal static void Connect(HudSettings settings, Func<GameplayConfig?> config, ManualLogSource log)
    {
        (_settings, _config, _log) = (settings, config, log);
    }

    public void Awake() => Guard(() =>
    {
        FindRoom();
        _isVisible = _settings!.ShowAtStart;
    });

    public void Update() => Guard(() =>
    {
        if (Input.GetKeyDown(_settings!.ToggleKey))
        {
            _isVisible = !_isVisible;
        }

        if (Input.GetKeyDown(_settings.TimerKey))
        {
            _timer.Toggle();
        }

        if (Input.GetKeyDown(_settings.ResetKey))
        {
            _timer.Reset();
        }

        if (_isVisible && Time.Elapsed.TotalSeconds >= _nextRoomCheck)
        {
            _nextRoomCheck = Time.Elapsed.TotalSeconds + RoomInterval;
            FindRoom();
        }
    });

    public void OnGUI()
    {
        if (_isVisible)
        {
            Guard(Draw);
        }
    }

    [HideFromIl2Cpp]
    private void FindRoom() => _rooms.Update(
        PlayerPrefs.GetString("RL_LastLoadedRoomId", ""),
        PlayerPrefs.GetString("RL_LastLoadedRoomName", ""),
        PlayerPrefs.GetString("RL_LastRoomLoadStartTime", ""));

    [HideFromIl2Cpp]
    private void Draw()
    {
        var (input, isClick, mouse) = (Event.current, Event.current.type == EventType.MouseDown, Event.current.mousePosition);
        if (!isClick && input.type != EventType.Repaint)
        {
            return;
        }

        var lines = HudContent.Build(_config!(), _rooms.Current, _timer, _settings!.Names, MenuTheme.IsOn);
        var before = (GUI.matrix, GUI.color);
        try
        {
            var scale = _settings.Scale * Math.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var left = Screen.width / scale - Width - Margin;
            var height = lines.Sum(HeightOf) + Margin;
            var top = Math.Max(0f, Math.Min(Screen.height / scale * _settings.Top, Screen.height / scale - height));
            if (!isClick)
            {
                Fill(new Rect(left, top, Width, height), Background);
                Fill(new Rect(left, top, 4f, height), Brand);
            }

            top += Margin * 0.5f;
            foreach (var line in lines)
            {
                var area = new Rect(left + Margin + 2f, top, Width - Margin * 2f, HeightOf(line));
                if (!isClick)
                {
                    Write(line, area);
                }
                else if (line.Tone == HudTone.Switch && area.Contains(mouse / scale))
                {
                    MenuTheme.Toggle();
                    input.Use();
                }

                top += HeightOf(line);
            }
        }
        finally
        {
            (GUI.matrix, GUI.color) = before;
        }
    }

    [HideFromIl2Cpp]
    private void Write(HudLine line, Rect area)
    {
        _style ??= new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
        if (line.Tone == HudTone.Switch)
        {
            Fill(new Rect(area.x, area.y + 2f, area.width, area.height - 4f), Button);
            area.x += 8f;
        }

        _style.fontSize = line.Tone switch
        {
            HudTone.Clock => 22,
            HudTone.Heading => 16,
            HudTone.Muted => 12,
            _ => 14
        };
        _style.fontStyle = line.Tone is HudTone.Heading or HudTone.Clock ? FontStyle.Bold : FontStyle.Normal;
        GUI.color = line.Tone switch
        {
            HudTone.Accent => new Color(1f, 0.76f, 0.42f, 1f),
            HudTone.Muted => new Color(0.72f, 0.74f, 0.79f, 1f),
            _ => Color.white
        };
        GUI.Label(area, line.Text, _style);
    }

    [HideFromIl2Cpp]
    private static void Fill(Rect area, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
    }

    [HideFromIl2Cpp]
    private static float HeightOf(HudLine line) => line.Tone switch
    {
        HudTone.Clock => ClockHeight,
        HudTone.Switch => SwitchHeight,
        _ => RowHeight
    };

    [HideFromIl2Cpp]
    private void Guard(Action action)
    {
        if (_failures >= MaxFailures)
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
            _isVisible = false;
            _log?.LogWarning(_failures < MaxFailures
                ? $"The overlay was hidden after a problem: {exception.Message}"
                : $"The overlay is off until the next start, because it keeps failing: {exception.Message}");
        }
    }
}
