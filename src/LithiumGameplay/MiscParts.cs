using RRUI;
using RRUI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LithiumGameplay;

// The game's own controls on one Settings > Misc page. They are read once, before anything is added to the page.
internal sealed record MiscTemplates(Transform Content, GameObject Header, GameObject Card, GameObject MainLabel, GameObject SmallLabel, GameObject Switch, GameObject Button, GameObject Chip)
{
    public bool IsAlive => Content != null;

    public static MiscTemplates? Find(Transform page)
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
            : new MiscTemplates(content, header.gameObject, card.gameObject, main.gameObject, small.gameObject, control.gameObject, button.gameObject, chip.gameObject);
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

internal static class MiscParts
{
    public const float RowSpacing = 20f;
    public const float RowHeight = 100f;

    private static readonly HashSet<string> KeptParts = new()
    {
        nameof(RoundedCorners), nameof(MultiGraphicButton), nameof(UIGradient), nameof(Hideable),
        nameof(SurfaceTheme), nameof(GraphicTheme), nameof(LabelTheme), nameof(ButtonTheme), nameof(ToggleTheme), nameof(SwitchTheme)
    };

    // Copies are stripped while they are switched off, so none of the game's own parts ever starts in them.
    public static T Assemble<T>(Func<Transform, T> build)
    {
        var workshop = new GameObject("Lithium UI workshop");
        workshop.SetActive(false);
        try
        {
            return build(workshop.transform);
        }
        finally
        {
            Object.DestroyImmediate(workshop);
        }
    }

    public static void RemoveOld(Transform content, string name)
    {
        foreach (var old in Enumerable.Range(0, content.childCount).Select(content.GetChild).Where(child => child.name == name).ToArray())
        {
            Object.DestroyImmediate(old.gameObject);
        }
    }

    public static GameObject TextButton(MiscTemplates templates, Transform parent, float? width)
    {
        var copy = Copy(templates.Button, parent);
        CenterTexts(copy);
        if (width is { } fixedWidth)
        {
            Width(copy, fixedWidth);
        }
        else
        {
            Grow(copy);
        }

        return copy;
    }

    public static GameObject Chip(MiscTemplates templates, Transform parent)
    {
        var copy = Copy(templates.Chip, parent);
        Width(copy, 290f);
        CenterTexts(copy);
        return copy;
    }

    public static void Listen(Button button, Action action)
    {
        button.interactable = true;
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(action);
    }

    public static Transform Card(MiscTemplates templates, Transform parent)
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

    public static Transform Row(Transform parent, float height)
    {
        var row = Create("Row", parent);
        var group = row.AddComponent<HorizontalLayoutGroup>();
        (group.childControlWidth, group.childControlHeight, group.childForceExpandWidth, group.childForceExpandHeight) = (true, true, false, false);
        (group.childAlignment, group.spacing) = (TextAnchor.MiddleLeft, RowSpacing);
        row.AddComponent<LayoutElement>().minHeight = height;
        return row.transform;
    }

    public static GameObject Column(Transform parent, float spacing)
    {
        var column = Create("Column", parent);
        var group = column.AddComponent<VerticalLayoutGroup>();
        (group.childControlWidth, group.childControlHeight, group.childForceExpandWidth, group.childForceExpandHeight) = (true, true, true, false);
        group.spacing = spacing;
        return column;
    }

    public static void Width(GameObject part, float width)
    {
        var size = SizeOf(part);
        (size.minWidth, size.preferredWidth, size.flexibleWidth) = (width, width, 0f);
    }

    public static void Grow(GameObject part) => SizeOf(part).flexibleWidth = 1f;

    public static void Fill(RectTransform area, float sides, float ends)
    {
        (area.anchorMin, area.anchorMax) = (Vector2.zero, Vector2.one);
        (area.offsetMin, area.offsetMax) = (new Vector2(sides, ends), new Vector2(-sides, -ends));
    }

    public static LayoutElement SizeOf(GameObject part) => part.GetComponent<LayoutElement>() is { } size && size != null ? size : part.AddComponent<LayoutElement>();

    public static GameObject Create(string name, Transform parent)
    {
        var part = new GameObject(name) { layer = parent.gameObject.layer };
        part.AddComponent<RectTransform>().SetParent(parent, false);
        return part;
    }

    public static GameObject Copy(GameObject template, Transform parent)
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

    private static void CenterTexts(GameObject part)
    {
        foreach (var label in part.GetComponentsInChildren<TMP_Text>(true))
        {
            label.alignment = TextAlignmentOptions.Center;
            Grow(label.gameObject);
        }
    }

    private static bool IsKept(MonoBehaviour part)
    {
        var type = part.GetIl2CppType();
        return type.Namespace is "UnityEngine.UI" or "TMPro" || KeptParts.Contains(type.Name);
    }
}
