using RRUI;
using RRUI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static LithiumGameplay.MiscParts;
using Object = UnityEngine.Object;

namespace LithiumGameplay;

internal sealed class StaffSection
{
    public const string StaffName = "Lithium Staff Panels";
    public const string SpeedrunName = "Lithium Speedrun Ranks";

    private const float CyclerWidth = 280f;
    private const float SearchWidth = 260f;
    private const float InputButtonWidth = 360f;
    private const float FieldRadius = 20f;

    // The font of the menus has no arrows or triangles.
    private const string ClosedSign = "+";
    private const string OpenSign = "\u2013";

    private static readonly Color FieldColor = new(0.5f, 0.5f, 0.5f, 0.25f);

    private readonly GameObject _root;
    private readonly MiscTemplates _templates;
    private readonly Action<Action> _guard;
    private readonly List<PanelView> _panels = new();
    private bool _wasVisible;

    private StaffSection(GameObject root, MiscTemplates templates, Action<Action> guard) => (_root, _templates, _guard) = (root, templates, guard);

    public bool IsAlive => _root != null;

    public bool IsOn(MiscTemplates page) => ReferenceEquals(page, _templates);

    public static StaffSection Build(string name, MiscTemplates templates, IReadOnlyList<StaffPanel> panels, Action<Action> guard)
    {
        RemoveOld(templates.Content, name);
        return Assemble(workshop =>
        {
            var root = Column(workshop, RowSpacing);
            root.name = name;
            var section = new StaffSection(root, templates, guard);
            foreach (var panel in panels)
            {
                section.AddPanel(panel);
            }

            root.transform.SetParent(templates.Content, false);
            root.transform.SetSiblingIndex(PlaceOf(name, templates.Content));
            section.Refresh();
            return section;
        });
    }

    public static void RemoveFrom(MiscTemplates page, string name)
    {
        if (page.IsAlive && page.Content.Find(name) is { } root && root != null)
        {
            Object.Destroy(root.gameObject);
        }
    }

    private static int PlaceOf(string name, Transform content)
    {
        var above = name == StaffName ? content.Find(SpeedrunName) : null;
        above = above == null ? content.Find(ThemeSection.SectionName) : above;
        return above == null ? 0 : above.GetSiblingIndex() + 1;
    }

    // Labels that were copied from the game get their old text back whenever the page is shown again.
    public void RefreshIf(bool isDue)
    {
        var isVisible = IsAlive && _root.activeInHierarchy;
        if (isVisible && (isDue || !_wasVisible))
        {
            Refresh();
        }

        _wasVisible = isVisible;
    }

    private void Refresh()
    {
        foreach (var view in _panels)
        {
            view.ShowTitle();
            var isExpanded = view.Panel.IsExpanded();
            if (isExpanded && view.Body is null)
            {
                BuildBody(view);
            }

            if (view.Body is { } body)
            {
                body.SetActive(isExpanded);
            }

            if (isExpanded)
            {
                view.Updates.ForEach(update => update());
            }
        }
    }

    private void AddPanel(StaffPanel panel)
    {
        var button = TextButton(_templates, _root.transform, null);
        SizeOf(button).minHeight = RowHeight;
        OnPress(button, panel.Toggle);
        _panels.Add(new PanelView(panel, button, TextSetter(button, () => $"{panel.Title} {(panel.IsExpanded() ? OpenSign : ClosedSign)}")));
    }

    private void BuildBody(PanelView view) => view.Body = Assemble(workshop =>
    {
        var (body, updates) = (Column(workshop, 25f), view.Updates);
        updates.Clear();
        foreach (var card in view.Panel.Cards)
        {
            var inside = Card(_templates, body.transform);
            var title = Label(_templates.MainLabel, inside);
            updates.Add(() => title.text = card.Title);
            var message = Label(_templates.SmallLabel, inside);
            updates.Add(() => Show(message, card.Message()));
            foreach (var row in card.Rows)
            {
                AddRow(Row(inside, RowHeight), row, updates);
            }

            if (!card.IsStatus)
            {
                message.transform.SetAsLastSibling();
            }
        }

        body.transform.SetParent(_root.transform, false);
        body.transform.SetSiblingIndex(view.Button.transform.GetSiblingIndex() + 1);
        return body;
    });

    private void AddRow(Transform parent, StaffRow row, List<Action> updates)
    {
        float? width = row.Controls.Any(control => control.Part == StaffPart.Input) ? InputButtonWidth
            : row.Controls.Any(control => control.Part == StaffPart.Value) ? CyclerWidth
            : null;
        foreach (var control in row.Controls)
        {
            switch (control.Part)
            {
                case StaffPart.Button:
                    var button = TextButton(_templates, parent, width);
                    OnPress(button, control.Press!);
                    Follow(button, control, updates);
                    break;
                case StaffPart.Choice:
                    var chip = Chip(_templates, parent);
                    var theme = chip.GetComponent<ToggleTheme>();
                    OnPress(chip, control.Press!);
                    Follow(chip, control, updates);
                    updates.Add(() => theme.Toggle(control.IsChosen!(), false));
                    break;
                case StaffPart.Value:
                    var value = Label(_templates.MainLabel, parent);
                    (value.alignment, value.enableWordWrapping, value.overflowMode) = (TextAlignmentOptions.Center, false, TextOverflowModes.Ellipsis);
                    FillRest(value.gameObject);
                    updates.Add(() => value.text = control.Text());
                    break;
                default:
                    AddField(parent, control, updates);
                    break;
            }
        }
    }

    private void AddField(Transform parent, StaffControl control, List<Action> updates)
    {
        var box = Create("Input", parent);
        FillRest(box);
        SizeOf(box).minHeight = RowHeight;
        var back = box.AddComponent<Image>();
        back.color = FieldColor;
        box.AddComponent<RoundedCorners>().radius = FieldRadius;
        var area = Create("Text Area", box.transform);
        Fill(area.GetComponent<RectTransform>(), 28f, 10f);
        area.AddComponent<RectMask2D>();
        var (hint, text) = (FieldLabel(_templates.SmallLabel, area.transform), FieldLabel(_templates.MainLabel, area.transform));

        var field = box.AddComponent<TMP_InputField>();
        (field.textViewport, field.textComponent, field.placeholder, field.targetGraphic) = (area.GetComponent<RectTransform>(), text, hint, back);
        (field.lineType, field.characterLimit, field.richText) = (TMP_InputField.LineType.SingleLine, 60, false);
        updates.Add(() => hint.text = control.Text());

        var search = TextButton(_templates, parent, SearchWidth);
        updates.Add(TextSetter(search, () => "Search"));
        OnPress(search, () => control.Submit!(field.text ?? ""));
    }

    private void OnPress(GameObject part, Action press) => Listen(part.GetComponent<MultiGraphicButton>(), () => _guard(press));

    private static void Follow(GameObject part, StaffControl control, List<Action> updates) => updates.Add(TextSetter(part, control.Text));

    private static Action TextSetter(GameObject part, Func<string> read)
    {
        var labels = part.GetComponentsInChildren<TMP_Text>(true).ToArray();
        return () =>
        {
            var text = read();
            foreach (var label in labels)
            {
                label.text = text;
            }
        };
    }

    private static TMP_Text Label(GameObject template, Transform parent) => Copy(template, parent).GetComponent<TMP_Text>();

    private static TMP_Text FieldLabel(GameObject template, Transform parent)
    {
        var label = Label(template, parent);
        (label.alignment, label.enableWordWrapping, label.text) = (TextAlignmentOptions.MidlineLeft, false, "");
        Fill(label.rectTransform, 0f, 0f);
        return label;
    }

    private static void FillRest(GameObject part)
    {
        var size = SizeOf(part);
        (size.minWidth, size.preferredWidth, size.flexibleWidth) = (0f, 0f, 1f);
    }

    private static void Show(TMP_Text label, string text)
    {
        label.gameObject.SetActive(text.Length > 0);
        label.text = text;
    }

    private sealed record PanelView(StaffPanel Panel, GameObject Button, Action ShowTitle)
    {
        public List<Action> Updates { get; } = new();

        public GameObject? Body { get; set; }
    }
}
