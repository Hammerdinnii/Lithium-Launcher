using System.Diagnostics;
using BepInEx.Configuration;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using RRUI;
using RRUI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using LegacyButton = AGUI.StackedUI.Button3DBase;
using ThemeSignal = ENNMDECGGLP;

namespace LithiumGameplay;

public sealed class DarkMode : MonoBehaviour
{
    private const int MaxFailures = 3;
    private const double CheckInterval = 0.35;
    private const double SurveyDelay = 2;
    private const double SurveyBudget = 1;

    private static readonly Stopwatch Time = Stopwatch.StartNew();

    private static ConfigEntry<bool>? _setting;
    private static ManualLogSource? _log;
    private static KeyCode _key;

    private readonly ColorLedger _ledger = new();
    private readonly Dictionary<ElementKind, int> _survey = new();
    private readonly Dictionary<int, (UIGradient Part, GradientColorKey[] Colors, GradientAlphaKey[] Alphas)> _gradients = new();
    private readonly HashSet<int> _checked = new();
    private Palette? _light;
    private Palette? _dark;
    private HashSet<int> _themed = new();
    private Queue<Graphic>? _unseen;
    private double _nextCheck;
    private double _surveyAt = double.MaxValue;
    private int _scene;
    private bool _isApplied;
    private int _failures;

    public DarkMode(IntPtr pointer)
        : base(pointer)
    {
    }

    public static bool IsOn => _setting?.Value == true;

    public static void Toggle()
    {
        if (_setting is not null)
        {
            _setting.Value = !_setting.Value;
        }
    }

    internal static void Connect(ConfigEntry<bool> setting, KeyCode key, ManualLogSource log)
    {
        (_setting, _key, _log) = (setting, key, log);
    }

    public void Update()
    {
        if (_failures >= MaxFailures)
        {
            return;
        }

        try
        {
            if (Input.GetKeyDown(_key))
            {
                Toggle();
            }

            if (_isApplied != IsOn || Time.Elapsed.TotalSeconds >= _nextCheck)
            {
                _nextCheck = Time.Elapsed.TotalSeconds + CheckInterval;
                Check();
            }

            Survey();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    [HideFromIl2Cpp]
    private void Check()
    {
        var themes = ThemesConfig._instance;
        if (themes == null || themes._light == null)
        {
            return;
        }

        if (_isApplied != IsOn)
        {
            Switch(themes, IsOn);
        }

        if (_isApplied)
        {
            RestyleLooseGradients();
        }

        var scene = SceneManager.GetActiveScene().handle;
        if (scene != _scene)
        {
            _scene = scene;
            ForgetDestroyedElements();
            PlanSurvey();
        }
    }

    [HideFromIl2Cpp]
    private void Switch(ThemesConfig themes, bool isOn)
    {
        var clock = Stopwatch.StartNew();
        if (_dark == null)
        {
            _light = themes._light;
            _light.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            (_dark, var changed, var kept) = DarkPalette.Create(_light);
            _log?.LogInfo($"2D RRUI dark mode is ready: {changed} palette entries get a dark version, {kept} stay as they are.");
        }

        var live = FindThemedGraphics();
        var labels = live.Select(graphic => graphic.TryCast<TMP_Text>()).ToArray();
        var styles = labels.Select(label => label is null ? default : StyleOf(label)).ToArray();
        var before = live.Select(graphic => DarkPalette.From(graphic.color)).ToArray();

        ApplyPalette();
        var hasOwnText = live.Select((graphic, index) => labels[index] is not null && !before[index].Matches(DarkPalette.From(graphic.color))).ToArray();

        themes._light = themes._dark = isOn ? _dark : _light;
        ApplyPalette();
        _isApplied = isOn;

        var restyled = 0;
        for (var index = 0; index < live.Count; index++)
        {
            var (graphic, now) = (live[index], DarkPalette.From(live[index].color));
            var color = _ledger.Switch(graphic.GetInstanceID(), isOn, before[index], now, hasOwnText[index]);
            if (!color.Matches(now))
            {
                graphic.color = DarkPalette.To(color);
                restyled++;
            }

            if (labels[index] is { } label && StyleOf(label) != styles[index])
            {
                (label.fontStyle, label.characterSpacing, label.wordSpacing, label.lineSpacing) = styles[index];
            }
        }

        if (isOn)
        {
            _log?.LogInfo($"Dark menus on: {_ledger.Count} of {live.Count} themed 2D elements changed color ({restyled} set one by one), in {clock.Elapsed.TotalMilliseconds:0} ms.");
        }
        else
        {
            RestoreLooseGradients();
            _log?.LogInfo($"Dark menus off: the game's own colors are back on {live.Count} themed 2D elements ({restyled} set one by one), in {clock.Elapsed.TotalMilliseconds:0} ms.");
            _ledger.Clear();
        }

        PlanSurvey();
    }

    [HideFromIl2Cpp]
    private static (FontStyles Style, float Characters, float Words, float Lines) StyleOf(TMP_Text label) =>
        (label.fontStyle, label.characterSpacing, label.wordSpacing, label.lineSpacing);

    [HideFromIl2Cpp]
    private static void ApplyPalette() => ThemeSignal.HCHAKBIHMDB?.Invoke(ThemeSignal.IEAKFNMKJLP);

    [HideFromIl2Cpp]
    private void RestyleLooseGradients()
    {
        foreach (var root in FindRoots())
        {
            foreach (var part in root.GetComponentsInChildren<UIGradient>())
            {
                if (_checked.Add(part.GetInstanceID()) && IsLoosePageGradient(part))
                {
                    GradientColorKey[] colors = part.gradient.colorKeys;
                    GradientAlphaKey[] alphas = part.gradient.alphaKeys;
                    _gradients[part.GetInstanceID()] = (part, colors, alphas);
                    Apply(part, DarkPalette.To(DarkTheme.PageGradient(DarkPalette.From(part.gradient)), colors), alphas);
                }
            }
        }
    }

    [HideFromIl2Cpp]
    private void RestoreLooseGradients()
    {
        foreach (var (part, colors, alphas) in _gradients.Values)
        {
            if (part != null)
            {
                Apply(part, colors, alphas);
            }
        }

        _gradients.Clear();
        _checked.Clear();
    }

    [HideFromIl2Cpp]
    private static void Apply(UIGradient part, GradientColorKey[] colors, GradientAlphaKey[] alphas)
    {
        var gradient = new Gradient();
        gradient.SetKeys(colors, alphas);
        part.MAHABBPDEOF = gradient;
    }

    [HideFromIl2Cpp]
    private void ForgetDestroyedElements()
    {
        _ledger.Prune(FindThemedGraphics().Select(graphic => graphic.GetInstanceID()).ToHashSet().Contains);
        foreach (var id in _gradients.Where(entry => entry.Value.Part == null).Select(entry => entry.Key).ToArray())
        {
            _gradients.Remove(id);
            _checked.Remove(id);
        }
    }

    [HideFromIl2Cpp]
    private bool IsLoosePageGradient(UIGradient part) =>
        part.GetComponent<PaletteThemeReference>() == null
        && part.GetComponentInParent<ButtonThemeBase>() == null
        && part.GetComponent<Graphic>() is { } graphic
        && graphic != null
        && ThemeElements.Classify(Describe(graphic)) == ElementKind.Unthemed
        && DarkTheme.IsPageGradient(DarkPalette.From(part.gradient));

    [HideFromIl2Cpp]
    private void PlanSurvey()
    {
        _unseen = null;
        _surveyAt = Time.Elapsed.TotalSeconds + SurveyDelay;
    }

    [HideFromIl2Cpp]
    private void Survey()
    {
        if (_unseen is null)
        {
            if (Time.Elapsed.TotalSeconds < _surveyAt)
            {
                return;
            }

            _surveyAt = double.MaxValue;
            _survey.Clear();
            _themed = FindThemedGraphics().Select(graphic => graphic.GetInstanceID()).ToHashSet();
            _unseen = new Queue<Graphic>(FindRoots().SelectMany(root => root.GetComponentsInChildren<Graphic>()).GroupBy(graphic => graphic.GetInstanceID()).Select(same => same.First()));
            return;
        }

        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalMilliseconds < SurveyBudget && _unseen.TryDequeue(out var graphic))
        {
            if (graphic != null)
            {
                var kind = ThemeElements.Classify(Describe(graphic));
                _survey[kind] = _survey.GetValueOrDefault(kind) + 1;
            }
        }

        if (_unseen.Count == 0)
        {
            _unseen = null;
            _log?.LogInfo($"Menu survey, dark mode {(_isApplied ? "on" : "off")}: {CountOf(ElementKind.Themed)} themed 2D elements; skipped {CountOf(ElementKind.Legacy3D)} legacy 3D or world, {CountOf(ElementKind.Picture)} pictures, {CountOf(ElementKind.Mask)} masks, {CountOf(ElementKind.Invisible)} invisible, {CountOf(ElementKind.Unthemed)} icons and artwork.");
        }
    }

    [HideFromIl2Cpp]
    private int CountOf(ElementKind kind) => _survey.GetValueOrDefault(kind);

    [HideFromIl2Cpp]
    private ElementFacts Describe(Graphic graphic) => new(
        HasThemePart: _themed.Contains(graphic.GetInstanceID()),
        IsPicture: graphic.TryCast<RawImage>() is not null,
        IsMask: graphic.GetComponent<Mask>() != null || graphic.GetComponent<RectMask2D>() != null,
        IsInsideLegacyButton: graphic.GetComponentInParent<LegacyButton>() != null,
        IsInsideMenuRoot: graphic.GetComponentInParent<PaletteTheme>() != null,
        Alpha: graphic.color.a);

    [HideFromIl2Cpp]
    private static List<PaletteTheme> FindRoots()
    {
        var roots = new List<PaletteTheme>();
        if (ThemeSignal.HCHAKBIHMDB is { } signal)
        {
            foreach (var listener in signal.GetInvocationList())
            {
                if (listener.Target?.TryCast<PaletteTheme>() is { } root && root != null && root.isActiveAndEnabled)
                {
                    roots.Add(root);
                }
            }
        }

        return roots;
    }

    [HideFromIl2Cpp]
    private static List<Graphic> FindThemedGraphics()
    {
        var found = new Dictionary<int, Graphic>();
        foreach (var root in FindRoots())
        {
            foreach (var part in root.GetComponentsInChildren<PaletteThemeReference>())
            {
                AddGraphics(part, Add);
            }
        }

        return found.Values.ToList();

        void Add(Graphic? graphic)
        {
            if (graphic != null)
            {
                found[graphic.GetInstanceID()] = graphic;
            }
        }
    }

    [HideFromIl2Cpp]
    private static void AddGraphics(PaletteThemeReference part, Action<Graphic?> add)
    {
        if (part.TryCast<SurfaceTheme>() is { } surface)
        {
            add(surface.image);
        }
        else if (part.TryCast<GraphicTheme>() is { } content)
        {
            add(content.useGraphicOverride ? content.graphicOverride : content.graphic);
        }
        else if (part.TryCast<ButtonThemeBase>() is { } button)
        {
            add(button.useSurfaceOverride ? button.surfaceOverride : button.surface);
            if ((button.useGraphicsOverride ? button.graphicsOverride : button.graphics) is { } graphics)
            {
                foreach (var graphic in graphics)
                {
                    add(graphic);
                }
            }
        }
        else if (part.TryCast<InputFieldTheme>() is { } field)
        {
            add(field.useSurfaceOverride ? field.surfaceOverride : field.surface);
            add(field.inputField?.textComponent);
            add(field.inputField?.placeholder);
        }
        else if (part.TryCast<DropdownTheme>() is { } dropdown)
        {
            add(dropdown.useSurfaceOverride ? dropdown.surfaceOverride : dropdown.surface);
        }
        else if (part.TryCast<SliderTheme>() is { } slider)
        {
            add(slider.sliderImage);
            add(slider.fillImage);
            add(slider.handleImage);
        }
    }

    [HideFromIl2Cpp]
    private void Fail(Exception exception)
    {
        _failures++;
        _unseen = null;
        _surveyAt = double.MaxValue;
        _isApplied = IsOn;
        _log?.LogWarning(_failures < MaxFailures
            ? $"Dark menus had a problem: {exception.Message}"
            : $"Dark menus stay as they are until the next start, because they keep failing: {exception.Message}");
    }
}
