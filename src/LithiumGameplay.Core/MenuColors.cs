namespace LithiumGameplay;

public sealed record ControlColors(
    ThemeColor Surface,
    IReadOnlyList<ThemeColor> SurfaceTints,
    ThemeColor Content,
    IReadOnlyList<ThemeColor> ContentTints,
    bool HasGradient = false);

public sealed record FieldColors(ThemeColor Surface, ThemeColor Text, ThemeColor Hint);

public sealed class MenuColors
{
    public const float SurfaceMaxSaturation = 0.14f;
    public const float SurfaceMinValue = 0.72f;
    public const float TextMaxSaturation = 0.18f;
    public const float TextMaxValue = 0.55f;
    public const float InvisibleAlpha = 0.01f;
    public const float WarmMinSaturation = 0.35f;
    public const float WarmMaxHue = 45f;
    public const float WarmMinHue = 345f;
    public const float WarmMinValue = 0.35f;
    public const double WarmTextContrast = 4.5;
    public const double HoverContrast = 1.6;
    public const double PressedContrast = 2.1;
    public const double HoverTextContrast = 3.5;

    private const float PanelMinValue = 0.98f;
    private const float CardMinValue = 0.9f;
    private const float RaisedMinValue = 0.85f;
    private const float MainTextMaxValue = 0.25f;
    private const float SolidAlpha = 0.5f;
    private const double MinContrast = 2.2;

    private static readonly double[] AccentContrasts = { WarmTextContrast, 4, 3.5, 3 };

    public static readonly MenuColors Dark = new(ThemeTones.Dark, null);

    private readonly ThemeTones _tones;
    private readonly ThemeColor _closestToText;

    private MenuColors(ThemeTones tones, GradientDirection? direction)
    {
        (_tones, Direction) = (tones, direction);
        _closestToText = tones.ClosestToText;
    }

    public GradientDirection? Direction { get; }

    public ThemeColor Start => _tones.Start;

    public ThemeColor End => _tones.End;

    public ThemeColor Panel => _tones.Panel;

    public ThemeColor Card => _tones.Card;

    public ThemeColor Raised => _tones.Raised;

    public ThemeColor Pressed => _tones.Pressed;

    public ThemeColor Lifted => _tones.Lifted;

    public ThemeColor Glow => _tones.Glow;

    public ThemeColor MainText => _tones.MainText;

    public ThemeColor MutedText => _tones.MutedText;

    public bool IsLight => _tones.IsLight;

    public static MenuColors? For(ThemeChoice choice) => choice.Mode switch
    {
        ThemeMode.Dark => Dark,
        ThemeMode.Solid => new MenuColors(ThemeTones.From(choice.ColorA, choice.ColorA), null),
        ThemeMode.Gradient => new MenuColors(ThemeTones.From(choice.ColorA, choice.ColorB), choice.Direction),
        _ => null
    };

    public static bool IsLightSurface(ThemeColor color) =>
        color.Alpha > InvisibleAlpha && color.Saturation <= SurfaceMaxSaturation && color.Value >= SurfaceMinValue;

    public static bool IsDarkText(ThemeColor color) =>
        color.Alpha > InvisibleAlpha && color.Saturation <= TextMaxSaturation && color.Value <= TextMaxValue;

    public static bool IsWarmAccent(ThemeColor color) =>
        color.Alpha > InvisibleAlpha && color.Saturation >= WarmMinSaturation && color.Hue is <= WarmMaxHue or >= WarmMinHue;

    public ThemeColor Surface(ThemeColor color)
    {
        if (!IsLightSurface(color))
        {
            return color;
        }

        var dark = color.Value >= PanelMinValue ? Panel
            : color.Value >= CardMinValue ? Card
            : color.Value >= RaisedMinValue ? Raised
            : ThemeColor.Blend(Raised, Pressed, (RaisedMinValue - color.Value) / (RaisedMinValue - SurfaceMinValue));
        return dark with { Alpha = color.Alpha };
    }

    public ThemeColor Surface(string role, ThemeColor color)
    {
        ThemeColor? dark = role switch
        {
            "PrimarySolid" => Panel,
            "SecondarySolid" or "HighlightSolid" => Card,
            "InputField" => Raised,
            _ => null
        };
        return role == "LimitedEventBgSolid" || !IsLightSurface(color) ? color
            : dark is { } chosen ? chosen with { Alpha = color.Alpha }
            : Surface(color);
    }

    public static bool IsColored(IEnumerable<ThemeColor> gradient) => gradient.Any(key => key with { Alpha = 1f } != ThemeColor.White);

    public (ThemeColor Color, IReadOnlyList<ThemeColor> Gradient) Background(string role, ThemeColor color, IReadOnlyList<ThemeColor> gradient) => role switch
    {
        "BackgroundAccent" => (color, PageGradient(gradient)),
        "HomeButtonBase" => (color, Shade(gradient, Pressed, Raised)),
        _ => (IsColored(gradient) ? color : Surface(role, color), gradient)
    };

    public static bool IsPageGradient(IReadOnlyList<ThemeColor> gradient) =>
        gradient.Count > 1 && IsLightSurface(gradient[^1]) && IsColored(gradient) && gradient.All(key => key.Value >= RaisedMinValue);

    public IReadOnlyList<ThemeColor> PageGradient(IReadOnlyList<ThemeColor> gradient) => Shade(gradient, Card, Panel);

    public (ThemeColor Tint, ThemeColor Background) Pattern(string role, ThemeColor tint, ThemeColor background) =>
        (role is "HomePage" or "WinterWonderlandHome" or "DialogPage") && IsLightSurface(tint)
            ? (Raised with { Alpha = tint.Alpha }, Panel with { Alpha = background.Alpha })
            : (tint, background);

    public ThemeColor Text(ThemeColor color) =>
        IsDarkText(color) ? (color.Value <= MainTextMaxValue ? MainText : MutedText) with { Alpha = color.Alpha }
        : IsWarmAccent(color) ? Accent(color)
        : color;

    public ControlColors Slider(ControlColors slider)
    {
        if (!IsLightSurface(slider.Surface))
        {
            return slider;
        }

        var tints = slider.SurfaceTints.Select((tint, index) => !IsLightSurface(tint) ? tint : (index == 0 ? Pressed : Lifted) with { Alpha = tint.Alpha }).ToArray();
        return slider with { SurfaceTints = tints, Content = Text(slider.Content) };
    }

    public FieldColors Field(FieldColors field)
    {
        var surface = Surface("InputField", field.Surface);
        var text = Text(field.Text);
        return IsSolidAndKept(field.Surface, surface) || IsHardToRead(text, field.Surface, surface)
            ? field
            : new FieldColors(surface, text, Text(field.Hint));
    }

    public ControlColors Control(ControlColors control)
    {
        if (control.SurfaceTints.Count == 0 || control.ContentTints.Count == 0)
        {
            return control;
        }

        if (control.HasGradient)
        {
            var disabled = Text(control.ContentTints[^1]);
            return disabled == control.ContentTints[^1] ? control : control with { ContentTints = control.ContentTints.SkipLast(1).Append(disabled).ToArray() };
        }

        var before = control.Surface.Times(control.SurfaceTints[0]);
        var (surface, surfaceTints) = IsLightSurface(before) ? WithClearSteps(control)
            : IsShade(control) ? (Glow with { Alpha = control.Surface.Alpha }, control.SurfaceTints)
            : (control.Surface, control.SurfaceTints);
        var after = surface.Times(surfaceTints[0]);
        if (IsSolidAndKept(before, after))
        {
            return control;
        }

        var (content, contentTints) = Recolor(control.Content, control.ContentTints, Text);
        return IsHardToRead(content.Times(contentTints[0]), before, after)
            ? control
            : control with { Surface = surface, SurfaceTints = surfaceTints, Content = content, ContentTints = contentTints };
    }

    private ThemeColor Accent(ThemeColor color)
    {
        var readable = AccentContrasts.Select(contrast => IsLight ? color.DarkenedAgainst(_closestToText, contrast) : color.BrightenedAgainst(_closestToText, contrast)).ToArray();
        return readable.FirstOrDefault(HasClearHue, readable[^1]);

        bool HasClearHue(ThemeColor accent) => accent.Saturation >= WarmMinSaturation && (!IsLight || accent.Value >= WarmMinValue);
    }

    private ThemeColor Clearer(ThemeColor state, ThemeColor rest, double contrast)
    {
        var (lighter, darker) = (state.BrightenedAgainst(rest, contrast), state.DarkenedAgainst(rest, contrast));
        var (usual, other) = IsLight ? (darker, lighter) : (lighter, darker);
        return this == Dark || IsReadable(MutedText, usual, HoverTextContrast) ? usual
            : other.ContrastWith(rest) >= contrast && IsReadable(MutedText, other, HoverTextContrast) ? other
            : IsReadable(MainText, usual, ThemeTones.TextContrast) || MainText.ContrastWith(other) < MainText.ContrastWith(usual) ? usual
            : other;
    }

    private static bool IsReadable(ThemeColor text, ThemeColor surface, double contrast) => text.ContrastWith(surface) >= contrast;

    private static bool IsShade(ControlColors control) =>
        IsDarkText(control.Surface) && control.SurfaceTints[0].Alpha < SolidAlpha && control.SurfaceTints.Any(tint => tint.Alpha > control.SurfaceTints[0].Alpha);

    private (ThemeColor Surface, IReadOnlyList<ThemeColor> Tints) WithClearSteps(ControlColors control)
    {
        var (surface, tints) = Recolor(control.Surface, control.SurfaceTints, Surface);
        var states = tints.Select(tint => surface.Times(tint) with { Alpha = tint.Alpha }).ToArray();
        Step(1, HoverContrast);
        Step(2, PressedContrast);
        return tints.Select(tint => surface.Times(tint) with { Alpha = tint.Alpha }).SequenceEqual(states)
            ? (surface, tints)
            : (ThemeColor.White with { Alpha = surface.Alpha }, states);

        void Step(int state, double contrast)
        {
            if (state < states.Length - 1 && control.SurfaceTints[state] != control.SurfaceTints[0])
            {
                states[state] = Clearer(states[state], states[0], contrast);
            }
        }
    }

    private static IReadOnlyList<ThemeColor> Shade(IReadOnlyList<ThemeColor> keys, ThemeColor first, ThemeColor rest) =>
        keys.Select((key, index) => (index == 0 ? first : rest) with { Alpha = key.Alpha }).ToArray();

    private static bool IsSolidAndKept(ThemeColor before, ThemeColor after) =>
        before.Alpha >= SolidAlpha && before == after && (before.Value > TextMaxValue || before.Saturation > TextMaxSaturation);

    private static bool IsHardToRead(ThemeColor text, ThemeColor before, ThemeColor after) =>
        before != after && after.Alpha >= SolidAlpha && text.Alpha > InvisibleAlpha && text.ContrastWith(after) < MinContrast;

    private static (ThemeColor Base, IReadOnlyList<ThemeColor> Tints) Recolor(
        ThemeColor color, IReadOnlyList<ThemeColor> tints, Func<ThemeColor, ThemeColor> recolor)
    {
        if (tints.All(tint => tint with { Alpha = 1f } == ThemeColor.White))
        {
            return (recolor(color), tints);
        }

        var mixed = tints.Select(tint => color.Times(tint) with { Alpha = tint.Alpha }).ToArray();
        var changed = mixed.Select(recolor).ToArray();
        return changed.SequenceEqual(mixed) ? (color, tints) : (ThemeColor.White with { Alpha = color.Alpha }, changed);
    }
}
