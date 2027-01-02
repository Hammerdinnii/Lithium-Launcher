using System.Diagnostics;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using RRUI;
using RRUI.Data;
using RRUI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using LegacyButton = AGUI.StackedUI.Button3DBase;

namespace LithiumGameplay;

public sealed class MenuTheme : MonoBehaviour
{
    private const int MaxFailures = 3;
    private const double CheckInterval = 0.35;
    private const double SurveyDelay = 2;
    private const double SurveyBudget = 1;

    private static readonly Stopwatch Time = Stopwatch.StartNew();

    private static ThemeSettings? _settings;
    private static ManualLogSource? _log;
    private static KeyCode _key;

    private readonly ColorLedger _ledger = new();
    private readonly GradientLayer _layer = new();
    private readonly Dictionary<ElementKind, int> _survey = new();
    private readonly Dictionary<int, (UIGradient Part, GradientColorKey[] Colors, GradientAlphaKey[] Alphas)> _gradients = new();
    private readonly HashSet<int> _checked = new();
    private readonly List<ThemeSection> _sections = new();
    private readonly HashSet<int> _pages = new();
    private List<PaletteTheme> _roots = new();
    private List<(Transform Place, int Pages)> _routers = new();
    private Palette? _light;
    private Palette? _palette;
    private MenuColors? _colors;
    private ThemeChoice _shown = ThemeSettings.Off;
    private (bool IsOn, ThemeChoice Choice) _told = (false, ThemeSettings.Off);
    private HashSet<int> _themed = new();
    private Queue<Graphic>? _unseen;
    private double _nextCheck;
    private double _surveyAt = double.MaxValue;
    private int _scene;
    private int _failures;
    private int _sectionFailures;

    public MenuTheme(IntPtr pointer)
        : base(pointer)
    {
    }

    public static bool IsOn => _settings?.IsOn == true;

    internal static List<MiscTemplates> Pages { get; } = new();

    public static void Toggle()
    {
        if (_settings is not null)
        {
            _settings.Save(!_settings.IsOn, _settings.Choice);
        }
    }

    internal static void Connect(ThemeSettings settings, KeyCode key, ManualLogSource log)
    {
        (_settings, _key, _log) = (settings, key, log);
    }

    public void Update()
    {
        if (_failures >= MaxFailures || _settings is null)
        {
            return;
        }

        try
        {
            if (Input.GetKeyDown(_key))
            {
                Toggle();
            }

            if (_shown != _settings.Shown || _told != (_settings.IsOn, _settings.Choice) || Time.Elapsed.TotalSeconds >= _nextCheck)
            {
                Check();
            }

            Survey();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    public void LateUpdate()
    {
        if (_failures >= MaxFailures || _settings is null)
        {
            return;
        }

        try
        {
            if (_routers.Any(router => router.Place != null && router.Place.childCount != router.Pages))
            {
                Check();
            }

            _layer.Align();
            GuardSections(() => _sections.ForEach(section => section.RefreshWhenShownAgain()));
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    public void OnDestroy()
    {
        try
        {
            _layer.Clear();
        }
        catch (Exception exception)
        {
            _log?.LogWarning($"The gradient could not be removed: {exception.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void Check()
    {
        _nextCheck = Time.Elapsed.TotalSeconds + CheckInterval;
        var themes = ThemesConfig._instance;
        if (themes == null || themes._light == null)
        {
            return;
        }

        _roots = MenuParts.FindRoots();
        if (_shown != _settings!.Shown)
        {
            Switch(themes, _settings.Shown);
        }

        if (_colors is { } colors)
        {
            RestyleLooseGradients(colors);
            _roots.ForEach(_layer.AddTo);
        }

        var routers = _roots.SelectMany(root => root.GetComponentsInChildren<Router>()).Select(router => router.transform).ToArray();
        var isNews = _told != (_settings.IsOn, _settings.Choice);
        _told = (_settings.IsOn, _settings.Choice);
        GuardSections(() => ShowSections(routers, isNews));
        _routers = routers.Select(router => (router, router.childCount)).ToList();
        var scene = SceneManager.GetActiveScene().handle;
        if (scene != _scene)
        {
            _scene = scene;
            ForgetDestroyedElements();
            PlanSurvey();
        }
    }

    [HideFromIl2Cpp]
    private void Switch(ThemesConfig themes, ThemeChoice choice)
    {
        var clock = Stopwatch.StartNew();
        if (_light == null)
        {
            _light = themes._light;
            _light.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        }

        if (_colors is not null)
        {
            RestoreLooseGradients();
            _layer.Clear();
            Apply(themes, _light, null);
            _ledger.Clear();
            Destroy(_palette);
            (_palette, _colors) = (null, null);
        }

        if (MenuColors.For(choice) is { } colors)
        {
            (_palette, var changed, var kept) = ThemePalette.Create(_light, colors);
            if (colors != MenuColors.Dark)
            {
                _layer.Paint(colors);
            }

            _colors = colors;
            var (live, restyled) = Apply(themes, _palette, colors);
            _log?.LogInfo($"Menu theme on, {ThemePresets.NameOf(choice)} ({choice.Mode}): {changed} palette entries changed, {kept} stayed; {_ledger.Count} of {live} themed 2D elements changed color ({restyled} set one by one), in {clock.Elapsed.TotalMilliseconds:0} ms.");
        }
        else
        {
            _log?.LogInfo($"Menu theme off: the game's own colors are back, in {clock.Elapsed.TotalMilliseconds:0} ms.");
        }

        _shown = choice;
        PlanSurvey();
    }

    [HideFromIl2Cpp]
    private (int Live, int Restyled) Apply(ThemesConfig themes, Palette palette, MenuColors? colors)
    {
        var live = MenuParts.FindThemedGraphics();
        var labels = live.Select(graphic => graphic.TryCast<TMP_Text>()).ToArray();
        var styles = labels.Select(label => label is null ? default : StyleOf(label)).ToArray();
        var before = live.Select(graphic => ThemePalette.From(graphic.color)).ToArray();

        MenuParts.ApplyPalette();
        var hasOwnText = live.Select((graphic, index) => labels[index] is not null && !before[index].Matches(ThemePalette.From(graphic.color))).ToArray();

        themes._light = themes._dark = palette;
        MenuParts.ApplyPalette();

        var restyled = 0;
        for (var index = 0; index < live.Count; index++)
        {
            var (graphic, now) = (live[index], ThemePalette.From(live[index].color));
            var color = _ledger.Switch(graphic.GetInstanceID(), colors, before[index], now, hasOwnText[index]);
            if (!color.Matches(now))
            {
                graphic.color = ThemePalette.To(color);
                restyled++;
            }

            if (labels[index] is { } label && StyleOf(label) != styles[index])
            {
                (label.fontStyle, label.characterSpacing, label.wordSpacing, label.lineSpacing) = styles[index];
            }
        }

        return (live.Count, restyled);
    }

    [HideFromIl2Cpp]
    private void ShowSections(IEnumerable<Transform> routers, bool isNews)
    {
        foreach (var page in routers.SelectMany(router => Enumerable.Range(0, router.childCount).Select(router.GetChild)).ToArray())
        {
            if (_pages.Add(page.GetInstanceID()) && ThemeSection.IsPage(page))
            {
                AddSection(page);
            }
        }

        _sections.RemoveAll(section => !section.IsAlive);
        if (isNews)
        {
            foreach (var section in _sections)
            {
                section.Refresh(_told.IsOn, _told.Choice);
            }
        }
    }

    [HideFromIl2Cpp]
    private void GuardSections(Action action)
    {
        if (_sectionFailures >= MaxFailures)
        {
            return;
        }

        try
        {
            action();
        }
        catch (Exception exception)
        {
            _sectionFailures++;
            _log?.LogWarning($"Settings > Misc: the theme controls had a problem: {exception.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void AddSection(Transform page)
    {
        var clock = Stopwatch.StartNew();
        if (MiscTemplates.Find(page) is { } templates)
        {
            Pages.RemoveAll(old => !old.IsAlive);
            Pages.Add(templates);
            var section = ThemeSection.Build(templates, IsOn, _settings!.Choice, _settings.Save);
            _sections.Add(section);
            _log?.LogInfo($"Settings > Misc: added the Lithium UI Theme section with {section.Controls} controls, in {clock.Elapsed.TotalMilliseconds:0} ms.");
        }
        else
        {
            _log?.LogWarning("Settings > Misc: the page looks different than expected, so it gets no theme controls.");
        }
    }

    [HideFromIl2Cpp]
    private static (FontStyles Style, float Characters, float Words, float Lines) StyleOf(TMP_Text label) =>
        (label.fontStyle, label.characterSpacing, label.wordSpacing, label.lineSpacing);

    [HideFromIl2Cpp]
    private void RestyleLooseGradients(MenuColors colors)
    {
        foreach (var root in _roots)
        {
            foreach (var part in root.GetComponentsInChildren<UIGradient>())
            {
                if (_checked.Add(part.GetInstanceID()) && IsLoosePageGradient(part))
                {
                    if (colors.Direction is not null)
                    {
                        _layer.Hide(part.GetComponent<Graphic>());
                        continue;
                    }

                    GradientColorKey[] keys = part.gradient.colorKeys;
                    GradientAlphaKey[] alphas = part.gradient.alphaKeys;
                    _gradients[part.GetInstanceID()] = (part, keys, alphas);
                    Apply(part, ThemePalette.To(colors.PageGradient(ThemePalette.From(part.gradient)), keys), alphas);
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
        _ledger.Prune(MenuParts.FindThemedGraphics().Select(graphic => graphic.GetInstanceID()).ToHashSet().Contains);
        _layer.Forget();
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
        && MenuColors.IsPageGradient(ThemePalette.From(part.gradient));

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
            _themed = MenuParts.FindThemedGraphics().Select(graphic => graphic.GetInstanceID()).ToHashSet();
            _unseen = new Queue<Graphic>(_roots.SelectMany(root => root == null ? Enumerable.Empty<Graphic>() : root.GetComponentsInChildren<Graphic>()).GroupBy(graphic => graphic.GetInstanceID()).Select(same => same.First()));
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
            _log?.LogInfo($"Menu survey, menu theme {(_colors is null ? "off" : "on")}: {CountOf(ElementKind.Themed)} themed 2D elements; skipped {CountOf(ElementKind.Legacy3D)} legacy 3D or world, {CountOf(ElementKind.Picture)} pictures, {CountOf(ElementKind.Mask)} masks, {CountOf(ElementKind.Invisible)} invisible, {CountOf(ElementKind.Unthemed)} icons and artwork.");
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
    private void Fail(Exception exception)
    {
        _failures++;
        _unseen = null;
        _surveyAt = double.MaxValue;
        _shown = _settings!.Shown;
        _log?.LogWarning(_failures < MaxFailures
            ? $"The menu theme had a problem: {exception.Message}"
            : $"The menu theme stays as it is until the next start, because it keeps failing: {exception.Message}");
    }
}
