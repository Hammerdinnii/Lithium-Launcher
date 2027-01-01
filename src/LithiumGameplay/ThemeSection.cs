using RRUI;
using RRUI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LithiumGameplay;

internal sealed class ThemeSection
{
    private const string SectionName = "Lithium UI Theme";
    private const string PageName = "Watch_Settings_Page_Misc_Tab";
    private const float RowSpacing = 20f;
    private const float RowHeight = 100f;
    private const float SwatchSize = 104f;
    private const float SwatchRing = 8f;
    private const float SwatchRadius = 20f;

    private static readonly HashSet<string> KeptParts = new()
    {
        nameof(RoundedCorners), nameof(MultiGraphicButton), nameof(UIGradient), nameof(Hideable),
        nameof(SurfaceTheme), nameof(GraphicTheme), nameof(LabelTheme), nameof(ButtonTheme), nameof(ToggleTheme), nameof(SwitchTheme)
    };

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

    public static ThemeSection? Build(Transform page, bool isOn, ThemeChoice choice, Action<bool, ThemeChoice> change)
    {
        if (Templates.Find(page) is not { } templates)
        {
            return null;
        }

        foreach (var old in Enumerable.Range(0, templates.Content.childCount).Select(templates.Content.GetChild).Where(child => child.name == SectionName).ToArray())
        {
            Object.DestroyImmediate(old.gameObject);
        }

        var workshop = new GameObject("Lithium UI workshop");
        workshop.SetActive(false);
        try
        {
            var root = Column(workshop.transform, 0f);
            root.name = SectionName;
            var section = new ThemeSection(root, change, choice);
            section.Fill(templates);
            root.transform.SetParent(templates.Content, false);
            root.transform.SetAsFirstSibling();
            section.Refresh(isOn, choice);
            return section;
        }
        finally
        {
            Object.DestroyImmediate(workshop);
        }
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

    private void Fill(Templates templates)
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

    private void ColorCard(Templates templates, Transform parent, string title, bool isSecond)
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

    private void Switch(Templates templates, Transform parent)
    {
        var copy = Copy(templates.Switch, parent);
        var theme = copy.GetComponent<SwitchTheme>();
        var button = copy.GetComponent<MultiGraphicButton>();
        Listen(button, () => _change(!_isOn, _choice));
        _updates.Add((isOn, _) => theme.Toggle(isOn, false));
    }

    private void Chip(Templates templates, Transform parent, string text, Func<ThemeChoice, bool> isChosen, Func<ThemeChoice, ThemeChoice> choose)
    {
        var copy = Copy(templates.Chip, parent);
        SetText(copy, text);
        Width(copy, 290f);
        foreach (var label in copy.GetComponentsInChildren<TMP_Text>(true))
        {
            label.alignment = TextAlignmentOptions.Center;
            Grow(label.gameObject);
        }

        var theme = copy.GetComponent<ToggleTheme>();
        OnClick(copy.GetComponent<MultiGraphicButton>(), choose);
        _updates.Add((_, choice) => theme.Toggle(isChosen(choice), false));
    }

    private void TextButton(Templates templates, Transform parent, string text, float? width, Func<ThemeChoice, ThemeChoice> choose)
    {
        var copy = Copy(templates.Button, parent);
        SetText(copy, text);
        foreach (var label in copy.GetComponentsInChildren<TMP_Text>(true))
        {
            label.alignment = TextAlignmentOptions.Center;
            Grow(label.gameObject);
        }

        if (width is { } fixedWidth)
        {
            Width(copy, fixedWidth);
        }
        else
        {
            Grow(copy);
        }

        OnClick(copy.GetComponent<MultiGraphicButton>(), choose);
    }

    private void OnClick(Button button, Func<ThemeChoice, ThemeChoice> choose) => Listen(button, () => _change(true, choose(_choice)));

    private void Listen(Button button, Action action)
    {
        button.interactable = true;
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(action);
        Controls++;
    }

    private static Transform Card(Templates templates, Transform parent)
    {
        var card = Copy(templates.Card, parent);
        var inside = card.GetComponentsInChildren<SurfaceTheme>(true).First(surface => surface.color == NGBJAKFDFHA.HighlightSolid).transform;
        while (inside.childCount > 0)
        {
            Object.DestroyImmediate(inside.GetChild(0).gameObject);
        }

        inside.GetComponent<VerticalLayoutGroup>().spacing = RowSpacing;
        return inside;
    }

    private Transform TitledRow(Templates templates, Transform parent, string title)
    {
        var row = Row(parent, RowHeight);
        Grow(Label(templates.MainLabel, row, title).gameObject);
        return row;
    }

    private static Transform Row(Transform parent, float height)
    {
        var row = Create("Row", parent);
        var group = row.AddComponent<HorizontalLayoutGroup>();
        (group.childControlWidth, group.childControlHeight, group.childForceExpandWidth, group.childForceExpandHeight) = (true, true, false, false);
        (group.childAlignment, group.spacing) = (TextAnchor.MiddleLeft, RowSpacing);
        row.AddComponent<LayoutElement>().minHeight = height;
        return row.transform;
    }

    private static GameObject Column(Transform parent, float spacing)
    {
        var column = Create("Column", parent);
        var group = column.AddComponent<VerticalLayoutGroup>();
        (group.childControlWidth, group.childControlHeight, group.childForceExpandWidth, group.childForceExpandHeight) = (true, true, true, false);
        group.spacing = spacing;
        return column;
    }

    private static (Image Ring, Image Fill) Swatch(Transform parent, float width)
    {
        var ring = Create("Swatch", parent);
        var size = ring.AddComponent<LayoutElement>();
        (size.minWidth, size.preferredWidth, size.minHeight, size.preferredHeight) = (width, width, SwatchSize, SwatchSize);
        var edge = ring.AddComponent<Image>();
        ring.AddComponent<RoundedCorners>().radius = SwatchRadius;

        var inside = Create("Color", ring.transform);
        var area = inside.GetComponent<RectTransform>();
        (area.anchorMin, area.anchorMax) = (Vector2.zero, Vector2.one);
        (area.offsetMin, area.offsetMax) = (new Vector2(SwatchRing, SwatchRing), new Vector2(-SwatchRing, -SwatchRing));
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

    private static void Width(GameObject part, float width)
    {
        var size = SizeOf(part);
        (size.minWidth, size.preferredWidth, size.flexibleWidth) = (width, width, 0f);
    }

    private static void Grow(GameObject part) => SizeOf(part).flexibleWidth = 1f;

    private static LayoutElement SizeOf(GameObject part) => part.GetComponent<LayoutElement>() is { } size && size != null ? size : part.AddComponent<LayoutElement>();

    private static GameObject Create(string name, Transform parent)
    {
        var part = new GameObject(name) { layer = parent.gameObject.layer };
        part.AddComponent<RectTransform>().SetParent(parent, false);
        return part;
    }

    private static GameObject Copy(GameObject template, Transform parent)
    {
        var copy = Object.Instantiate(template, parent, false);
        copy.name = template.name;
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var part in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (part != null && !IsKept(part))
                {
                    Object.DestroyImmediate(part);
                }
            }
        }

        copy.SetActive(true);
        return copy;
    }

    private static bool IsKept(MonoBehaviour part)
    {
        var type = part.GetIl2CppType();
        return type.Namespace is "UnityEngine.UI" or "TMPro" || KeptParts.Contains(type.Name);
    }

    private sealed record Templates(Transform Content, GameObject Header, GameObject Card, GameObject MainLabel, GameObject SmallLabel, GameObject Switch, GameObject Button, GameObject Chip)
    {
        public static Templates? Find(Transform page)
        {
            var toggles = page.GetComponentsInChildren<ToggleTheme>(true);
            var switches = toggles.Where(toggle => toggle.TryCast<SwitchTheme>() is not null).ToArray();
            var control = switches.FirstOrDefault(toggle => toggle.gameObject.activeInHierarchy) ?? switches.FirstOrDefault();
            var chip = toggles.FirstOrDefault(toggle => toggle.toggleType == ANEKOPOIEJE.Chips);
            var button = page.GetComponentsInChildren<ButtonTheme>(true).FirstOrDefault(theme => theme.buttonType == EEMHKKCPPNI.Secondary);
            if (control is null || chip is null || button is null || Climb(control.transform, IsCard) is not { } card || Climb(card, IsContent) is not { } content)
            {
                return null;
            }

            var labels = card.GetComponentsInChildren<LabelTheme>(true);
            var main = labels.FirstOrDefault(label => label.color == JDOLBJAOGPC.MainPrimary);
            var small = labels.FirstOrDefault(label => label.color == JDOLBJAOGPC.MainSecondary);
            var header = content.GetComponentsInChildren<LabelTheme>(true).FirstOrDefault(label => label.color == JDOLBJAOGPC.MainPrimary);
            return main is null || small is null || header is null ? null
                : new Templates(content, header.gameObject, card.gameObject, main.gameObject, small.gameObject, control.gameObject, button.gameObject, chip.gameObject);
        }

        private static Transform? Climb(Transform part, Func<Transform, bool> isWanted)
        {
            for (var parent = part.parent; parent != null; parent = parent.parent)
            {
                if (isWanted(parent))
                {
                    return parent;
                }
            }

            return null;
        }

        private static bool IsCard(Transform part) => part.GetComponent<SurfaceTheme>() is { } surface && surface != null && surface.color == NGBJAKFDFHA.LineColor;

        private static bool IsContent(Transform part) => part.GetComponent<ContentSizeFitter>() != null && part.GetComponent<VerticalLayoutGroup>() != null;
    }
}
