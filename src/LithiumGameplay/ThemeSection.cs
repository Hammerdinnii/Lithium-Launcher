using RRUI;
using RRUI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static LithiumGameplay.MiscParts;

namespace LithiumGameplay;

internal sealed class ThemeSection
{
    public const string SectionName = "Lithium UI Theme";
    private const string PageName = "Watch_Settings_Page_Misc_Tab";
    private const float SwatchSize = 104f;
    private const float SwatchRing = 8f;
    private const float SwatchRadius = 20f;

    private readonly GameObject _root;
    private readonly List<Action<bool, ThemeChoice>> _updates = new();
    private readonly Action<bool, ThemeChoice> _change;
    private bool _isOn;
    private bool _wasVisible;
    private ThemeChoice _choice;

    private ThemeSection(GameObject root, Action<bool, ThemeChoice> change, ThemeChoice choice) => (_root, _change, _choice) = (root, change, choice);

    public int Controls { get; private set; }

    public bool IsAlive => _root != null;

    public static bool IsPage(Transform page) => page.name.Contains(PageName, StringComparison.Ordinal);

    public static ThemeSection Build(MiscTemplates templates, bool isOn, ThemeChoice choice, Action<bool, ThemeChoice> change)
    {
        RemoveOld(templates.Content, SectionName);
        return Assemble(workshop =>
        {
            var root = Column(workshop, 0f);
            root.name = SectionName;
            var section = new ThemeSection(root, change, choice);
            section.Fill(templates);
            root.transform.SetParent(templates.Content, false);
            root.transform.SetAsFirstSibling();
            section.Refresh(isOn, choice);
            return section;
        });
    }

    public void Refresh(bool isOn, ThemeChoice choice)
    {
        (_isOn, _choice) = (isOn, choice);
        foreach (var update in _updates)
        {
            update(isOn, choice);
        }
    }

    public void RefreshWhenShownAgain()
    {
        var isVisible = IsAlive && _root.activeInHierarchy;
        if (isVisible && !_wasVisible)
        {
            Refresh(_isOn, _choice);
        }

        _wasVisible = isVisible;
    }

    private void Fill(MiscTemplates templates)
    {
        var header = Copy(templates.Header, _root.transform);
        SetText(header, SectionName);
        var body = Column(_root.transform, 25f).transform;

        var main = Card(templates, body);
        var mainRow = Row(main, 120f);
        var texts = Column(mainRow, 5f);
        Grow(texts);
        Label(templates.MainLabel, texts.transform, "Custom 2D UI Theme");
        Label(templates.SmallLabel, texts.transform, "Your own colors for the flat 2D menus. They change right away.");
        Switch(templates, mainRow);

        var look = Card(templates, body);
        _updates.Add((isOn, _) => look.parent.gameObject.SetActive(isOn));
        var modes = TitledRow(templates, look, "Theme Mode");
        foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Solid, ThemeMode.Gradient })
        {
            Chip(templates, modes, mode.ToString(), choice => choice.Mode == mode, choice => choice with { Mode = mode });
        }

        var presets = TitledRow(templates, look, "Preset");
        TextButton(templates, presets, "Previous", 280f, choice => ThemePresets.Next(choice, -1));
        var name = Label(templates.MainLabel, presets, "");
        Width(name.gameObject, 480f);
        name.alignment = TextAlignmentOptions.Center;
        _updates.Add((_, choice) => name.text = ThemePresets.NameOf(choice));
        TextButton(templates, presets, "Next", 280f, choice => ThemePresets.Next(choice, 1));

        ColorCard(templates, body, "Color A", isSecond: false);
        ColorCard(templates, body, "Color B", isSecond: true);

        var course = Card(templates, body);
        _updates.Add((isOn, choice) => course.parent.gameObject.SetActive(isOn && choice.Mode == ThemeMode.Gradient));
        var directions = TitledRow(templates, course, "Gradient Direction");
        foreach (var direction in Enum.GetValues<GradientDirection>())
        {
            Chip(templates, directions, direction.ToString(), choice => choice.Direction == direction, choice => choice with { Direction = direction });
        }

        var reset = Row(body, RowHeight);
        _updates.Add((isOn, _) => reset.gameObject.SetActive(isOn));
        TextButton(templates, reset, "Reset to Lithium Dark", null, _ => ThemeChoice.LithiumDark);
    }

    private void ColorCard(MiscTemplates templates, Transform parent, string title, bool isSecond)
    {
        var card = Card(templates, parent);
        _updates.Add((isOn, choice) => card.parent.gameObject.SetActive(isOn && (choice.Mode == ThemeMode.Gradient || choice.Mode == ThemeMode.Solid && !isSecond)));

        var top = TitledRow(templates, card, title);
        var code = Label(templates.SmallLabel, top, "");
        code.alignment = TextAlignmentOptions.MidlineRight;
        Width(code.gameObject, 300f);
        var sample = Swatch(top, 200f);
        _updates.Add((_, choice) =>
        {
            code.text = choice.ColorOf(isSecond).ToHex();
            sample.Fill.color = ThemePalette.To(choice.ColorOf(isSecond));
            sample.Ring.color = code.color;
        });

        var swatches = Row(card, SwatchSize);
        foreach (var color in ThemeChoice.Swatches)
        {
            var (ring, fill) = Swatch(swatches, SwatchSize);
            fill.color = ThemePalette.To(color);
            var button = ring.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            var tints = button.colors;
            (tints.highlightedColor, tints.pressedColor, tints.selectedColor) = (new Color(0.8f, 0.8f, 0.8f), new Color(0.6f, 0.6f, 0.6f), Color.white);
            button.colors = tints;
            OnClick(button, choice => choice.WithColor(isSecond, color));
            _updates.Add((_, choice) => ring.color = choice.ColorOf(isSecond).ToHex() == color.ToHex() ? code.color : Color.clear);
        }

        var steps = Row(card, RowHeight);
        Step("Hue -", color => color.WithHueMovedBy(-ThemeChoice.HueStep));
        Step("Hue +", color => color.WithHueMovedBy(ThemeChoice.HueStep));
        Step("Darker", color => color.WithLightnessMovedBy(-ThemeChoice.BrightnessStep));
        Step("Brighter", color => color.WithLightnessMovedBy(ThemeChoice.BrightnessStep));

        void Step(string text, Func<ThemeColor, ThemeColor> move) =>
            TextButton(templates, steps, text, null, choice => choice.WithColor(isSecond, move(choice.ColorOf(isSecond))));
    }

    private void Switch(MiscTemplates templates, Transform parent)
    {
        var copy = Copy(templates.Switch, parent);
        var theme = copy.GetComponent<SwitchTheme>();
        var button = copy.GetComponent<MultiGraphicButton>();
        Listen(button, () => _change(!_isOn, _choice));
        _updates.Add((isOn, _) => theme.Toggle(isOn, false));
    }

    private void Chip(MiscTemplates templates, Transform parent, string text, Func<ThemeChoice, bool> isChosen, Func<ThemeChoice, ThemeChoice> choose)
    {
        var copy = MiscParts.Chip(templates, parent);
        SetText(copy, text);
        var theme = copy.GetComponent<ToggleTheme>();
        OnClick(copy.GetComponent<MultiGraphicButton>(), choose);
        _updates.Add((_, choice) => theme.Toggle(isChosen(choice), false));
    }

    private void TextButton(MiscTemplates templates, Transform parent, string text, float? width, Func<ThemeChoice, ThemeChoice> choose)
    {
        var copy = MiscParts.TextButton(templates, parent, width);
        SetText(copy, text);
        OnClick(copy.GetComponent<MultiGraphicButton>(), choose);
    }

    private void OnClick(Button button, Func<ThemeChoice, ThemeChoice> choose) => Listen(button, () => _change(true, choose(_choice)));

    private void Listen(Button button, Action action)
    {
        MiscParts.Listen(button, action);
        Controls++;
    }

    private Transform TitledRow(MiscTemplates templates, Transform parent, string title)
    {
        var row = Row(parent, RowHeight);
        Grow(Label(templates.MainLabel, row, title).gameObject);
        return row;
    }

    private static (Image Ring, Image Fill) Swatch(Transform parent, float width)
    {
        var ring = Create("Swatch", parent);
        var size = ring.AddComponent<LayoutElement>();
        (size.minWidth, size.preferredWidth, size.minHeight, size.preferredHeight) = (width, width, SwatchSize, SwatchSize);
        var edge = ring.AddComponent<Image>();
        ring.AddComponent<RoundedCorners>().radius = SwatchRadius;

        var inside = Create("Color", ring.transform);
        MiscParts.Fill(inside.GetComponent<RectTransform>(), SwatchRing, SwatchRing);
        var fill = inside.AddComponent<Image>();
        fill.raycastTarget = false;
        inside.AddComponent<RoundedCorners>().radius = SwatchRadius - SwatchRing / 2f;
        return (edge, fill);
    }

    private TMP_Text Label(GameObject template, Transform parent, string text)
    {
        var copy = Copy(template, parent);
        SetText(copy, text);
        return copy.GetComponent<TMP_Text>();
    }

    private void SetText(GameObject part, string text)
    {
        foreach (var label in part.GetComponentsInChildren<TMP_Text>(true))
        {
            _updates.Add((_, _) => label.text = text);
        }
    }
}
