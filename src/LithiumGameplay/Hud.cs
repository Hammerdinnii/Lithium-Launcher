using System.Diagnostics;
using System.Globalization;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LithiumGameplay;

public sealed class Hud : MonoBehaviour
{
    private const int MaxFailures = 3;
    private const float RoomInterval = 2f;
    private const double StartInterval = 0.05;
    private const double SignInterval = 0.2;
    private const float Width = 360f;
    private const float Margin = 14f;
    private const float RowHeight = 21f;
    private const float ClockHeight = 32f;
    private const float SwitchHeight = 30f;
    private const float TextRoom = 4f;

    private static readonly Stopwatch Time = Stopwatch.StartNew();
    internal static readonly Color Background = new(0.05f, 0.06f, 0.08f, 0.86f);
    private static readonly Color Button = new(0.2f, 0.22f, 0.27f, 0.95f);
    private static readonly Color Brand = new(0.92f, 0.23f, 0.36f, 1f);

    private static HudSettings? _settings;
    private static Func<GameplayConfig?>? _config;
    private static ManualLogSource? _log;
    private static GameWorld? _world;
    private static SpeedrunDesk? _runs;

    private readonly SpeedrunTimer _speedrun = new(new MatchTimer(() => Time.Elapsed), new PersonalBests(PersonalBests.DefaultPath), isOn: false);
    private readonly RoomTracker _rooms = new();
    private GUIStyle? _style;
    private double _nextRoomCheck;
    private double _nextSigns;
    private int _scene;
    private bool _isVisible;
    private bool _ignoresScenes;
    private bool _ignoresSigns;
    private int _failures;

    public Hud(IntPtr pointer)
        : base(pointer)
    {
    }

    internal static void Connect(HudSettings settings, Func<GameplayConfig?> config, GameWorld world, SpeedrunDesk? runs, ManualLogSource log)
    {
        (_settings, _config, _world, _runs, _log) = (settings, config, world, runs, log);
    }

    public void Awake() => Guard(() =>
    {
        FindRoom();
        _speedrun.IsOn = _settings!.AutoTimer.Value;
        _isVisible = _settings.ShowAtStart;
    });

    public void Update() => Guard(() =>
    {
        FollowScene();
        WatchRun();
        if (Input.GetKeyDown(_settings!.ToggleKey))
        {
            _isVisible = !_isVisible;
        }

        if (Input.GetKeyDown(_settings.TimerKey))
        {
            _speedrun.StartOrStop();
            _runs?.HideLine();
        }

        if (Input.GetKeyDown(_settings.ResetKey))
        {
            _speedrun.Reset();
            _runs?.HideLine();
        }

        if (Input.GetKeyDown(_settings.AutoTimerKey))
        {
            SwitchAutoTimer();
        }

        if (Input.GetKeyDown(_settings.FinishKey) && _speedrun.CanFinish)
        {
            FinishOrUndo();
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
    private void FollowScene()
    {
        if (_ignoresScenes)
        {
            return;
        }

        try
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.handle != _scene)
            {
                _scene = scene.handle;
                var name = scene.name;
                if (_speedrun.EnterScene(name, _scene))
                {
                    _log!.LogInfo($"Scene: {_speedrun.Place!.Title} ({name}){DescribeTimer()}.");
                }

                if (_speedrun.Place?.IsTimed == true && _speedrun.Result is null)
                {
                    _runs?.HideLine();
                }
            }
        }
        catch (Exception exception)
        {
            _ignoresScenes = true;
            _log?.LogWarning($"The auto speedrun timer is off until the next start, because the current scene could not be read: {exception.Message}");
        }
    }

    [HideFromIl2Cpp]
    private string DescribeTimer() => _speedrun switch
    {
        { IsOn: false } => "",
        { Place.IsTimed: true } => ", speedrun timer started",
        { Activity: not null, FadeOut: { Ticks: > 0 } fadeOut } => string.Create(CultureInfo.InvariantCulture, $", {fadeOut.TotalSeconds:0.0} s of fade-out not counted"),
        _ => ""
    };

    [HideFromIl2Cpp]
    private void WatchRun()
    {
        var now = Time.Elapsed.TotalSeconds;
        if (_ignoresSigns || now < _nextSigns || _speedrun.Place?.IsTimed != true)
        {
            return;
        }

        var wasStarting = _speedrun.IsStarting;
        _nextSigns = now + (wasStarting ? StartInterval : SignInterval);
        try
        {
            _speedrun.Observe(_world!.ReadSigns());
        }
        catch (Exception exception)
        {
            _ignoresSigns = true;
            _log!.LogInfo($"The speedrun timer counts from scene to scene until the next start, and runs are not ranked: {exception.Message}");
            return;
        }

        if (wasStarting && !_speedrun.IsStarting)
        {
            _log!.LogInfo(_speedrun.BlackScreen is { } black
                ? string.Create(CultureInfo.InvariantCulture, $"Speedrun start: {black.TotalSeconds:0.0} s of black screen not counted.")
                : "Speedrun start: the time counts from the scene.");
        }
    }

    [HideFromIl2Cpp]
    private void FinishOrUndo()
    {
        if (_speedrun.FinishOrUndo() is { } result)
        {
            _runs?.Finish(result);
            _log!.LogInfo($"Speedrun finished: {result.Activity.Title}, {GameText.LongClock(result.Time)}, {(result.IsSaved ? "saved as the new best" : result.IsBest ? "a new best that could not be saved" : "not a new best")}.");
        }
        else
        {
            _runs?.TakeBack();
            _log!.LogInfo("The last speedrun result was taken back.");
        }
    }

    [HideFromIl2Cpp]
    private void SwitchAutoTimer() => _settings!.AutoTimer.Value = _speedrun.IsOn = !_speedrun.IsOn;

    [HideFromIl2Cpp]
    private void FindRoom() => GameWorld.ReadRoom(_rooms);

    [HideFromIl2Cpp]
    private void Draw()
    {
        var (input, isClick, mouse) = (Event.current, Event.current.type == EventType.MouseDown, Event.current.mousePosition);
        if (!isClick && input.type != EventType.Repaint)
        {
            return;
        }

        var lines = HudContent.Build(_config!(), _rooms.Current, _speedrun, _settings!.Names, MenuTheme.IsOn, _runs?.Line ?? "");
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
                else if (line.Action != HudAction.None && area.Contains(mouse / scale))
                {
                    Use(line.Action);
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
    private void Use(HudAction action)
    {
        if (action == HudAction.AutoTimer)
        {
            SwitchAutoTimer();
        }
        else
        {
            MenuTheme.Toggle();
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
        GUI.Label(new Rect(area.x, area.y - TextRoom, area.width, area.height + TextRoom * 2f), line.Text, _style);
    }

    [HideFromIl2Cpp]
    internal static void Fill(Rect area, Color color)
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
