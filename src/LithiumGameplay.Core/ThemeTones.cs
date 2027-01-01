namespace LithiumGameplay;

public sealed record ThemeTones(
    ThemeColor Start,
    ThemeColor End,
    ThemeColor Panel,
    ThemeColor Card,
    ThemeColor Raised,
    ThemeColor Pressed,
    ThemeColor Lifted,
    ThemeColor Glow,
    ThemeColor MainText,
    ThemeColor MutedText)
{
    public const double TextContrast = 4.5;
    public const double LiftContrast = 1.6;
    public const double ShadeContrast = 1.25;
    public const float HoverLayer = 0.3f;
    public const float PressedLayer = 0.4f;

    private const double DarkestLight = 0.181;
    private const double LightestDark = 0.179;
    private const float CardSoftness = 0.25f;
    private const double LargeTextContrast = 3;
    private const double LeastContrast = 1.15;
    private const int GlowSteps = 50;

    public static readonly ThemeTones Dark = new(
        ThemeColor.FromHex("16181D"),
        ThemeColor.FromHex("16181D"),
        ThemeColor.FromHex("16181D"),
        ThemeColor.FromHex("22252E"),
        ThemeColor.FromHex("323744"),
        ThemeColor.FromHex("464D60"),
        ThemeColor.FromHex("5A6379"),
        ThemeColor.FromHex("7A8294"),
        ThemeColor.FromHex("ECEFF4"),
        ThemeColor.FromHex("A8B0BE"));

    private static readonly ThemeColor DarkText = ThemeColor.FromHex("1E2128");
    private static readonly ThemeColor MutedDarkText = ThemeColor.FromHex("4A505C");
    private static readonly ThemeColor Black = new(0f, 0f, 0f);

    public bool IsLight => MainText.Luminance < Panel.Luminance;

    public ThemeColor ClosestToText => IsLight ? Backgrounds.MinBy(color => color.Luminance) : Backgrounds.MaxBy(color => color.Luminance);

    private IEnumerable<ThemeColor> Backgrounds => new[] { Start, End, Panel, Card, Raised };

    public static ThemeTones From(ThemeColor first, ThemeColor second)
    {
        var isLight = Along(first, second).Average(color => color.Luminance) > LightestDark;
        var (start, end) = isLight ? Brighten(first, second) : (Dim(first), Dim(second));
        var panel = ThemeColor.Blend(start, end, 0.5f);
        var levels = isLight ? LightLevels(panel.Luminance) : DarkLevels(panel.Luminance);
        var (card, raised, pressed, lifted) = (At(levels.Card), At(levels.Raised), At(levels.Pressed), At(levels.Lifted));

        var plain = new ThemeTones(start, end, panel, card, raised, pressed, lifted, Black, isLight ? Black : ThemeColor.White, default);
        var nearest = plain.ClosestToText;
        var soft = isLight ? DarkText : Dark.MainText;
        var main = soft.ContrastWith(nearest) >= TextContrast ? soft : plain.MainText;
        var muted = isLight ? MutedDarkText.DarkenedAgainst(nearest, TextContrast) : Dark.MutedText.BrightenedAgainst(nearest, TextContrast);
        return plain with { MainText = main, MutedText = muted, Glow = FindGlow(Along(start, end).Append(card).ToArray(), main, isLight) };

        ThemeColor At(double luminance) => ThemeColor.Blend(panel, new ThemeColor(panel.Value, panel.Value, panel.Value), CardSoftness).WithLuminance(luminance);
    }

    public static ThemeColor Over(ThemeColor background, ThemeColor layer, float alpha) => background.MixedInLight(layer, alpha);

    private static (double Card, double Raised, double Pressed, double Lifted) DarkLevels(double page)
    {
        var above = page * 1.6 + 0.01;
        var (card, raised) = above <= 0.05 ? (above, above * 1.7 + 0.012) : (page * 0.42, page * 0.63 + 0.006);
        return (card, raised, raised + 0.04, raised + 0.06);
    }

    private static (double Card, double Raised, double Pressed, double Lifted) LightLevels(double page)
    {
        var card = page <= 0.8 ? page + (1 - page) * 0.5 : page * 0.88;
        return (card, card * 0.86, card * 0.66, card * 0.48);
    }

    private static ThemeColor Dim(ThemeColor color) => color.Luminance > LightestDark ? color.WithLuminance(LightestDark) : color;

    private static (ThemeColor Start, ThemeColor End) Brighten(ThemeColor start, ThemeColor end)
    {
        for (var floor = DarkestLight; Along(start, end).Min(color => color.Luminance) < DarkestLight - 0.001 && floor < 1; floor += 0.01)
        {
            (start, end) = (AtLeast(start, floor), AtLeast(end, floor));
        }

        return (start, end);

        static ThemeColor AtLeast(ThemeColor color, double luminance) => color.Luminance < luminance ? color.WithLuminance(luminance) : color;
    }

    private static ThemeColor FindGlow(IReadOnlyList<ThemeColor> backgrounds, ThemeColor text, bool isLight)
    {
        var middle = backgrounds.Average(background => background.Luminance);
        var glows = Enumerable.Range(0, GlowSteps + 1)
            .Select(step => Dark.Glow.WithLuminance(step / (double)GlowSteps))
            .Select(glow => (Color: glow, Contrast: backgrounds.Min(background => Over(background, glow, HoverLayer).ContrastWith(background)), Text: backgrounds.Min(background => TextOn(background, glow))))
            .ToArray();
        return Find(TextContrast) ?? Find(LargeTextContrast) ?? glows.MaxBy(glow => glow.Contrast).Color;

        double TextOn(ThemeColor background, ThemeColor glow) =>
            Math.Min(text.ContrastWith(Over(background, glow, HoverLayer)), text.ContrastWith(Over(background, glow, PressedLayer)));

        ThemeColor? Find(double textContrast)
        {
            var readable = glows.Where(glow => glow.Text >= textContrast && glow.Contrast >= LeastContrast).ToArray();
            var shade = Pick(readable.Where(glow => glow.Color.Luminance < middle).Reverse(), ShadeContrast);
            var lift = Pick(readable.Where(glow => glow.Color.Luminance >= middle), LiftContrast);
            return isLight ? shade ?? lift : lift ?? shade;
        }

        static ThemeColor? Pick(IEnumerable<(ThemeColor Color, double Contrast, double Text)> candidates, double wanted)
        {
            var glows = candidates.ToArray();
            return glows.Length == 0 ? null
                : glows.Any(glow => glow.Contrast >= wanted) ? glows.First(glow => glow.Contrast >= wanted).Color
                : glows.MaxBy(glow => glow.Contrast).Color;
        }
    }

    private static IEnumerable<ThemeColor> Along(ThemeColor start, ThemeColor end) =>
        Enumerable.Range(0, 9).Select(step => ThemeColor.Blend(start, end, step / 8f));
}
