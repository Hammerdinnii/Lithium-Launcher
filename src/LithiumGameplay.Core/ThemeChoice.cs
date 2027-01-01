namespace LithiumGameplay;

public enum ThemeMode
{
    Off,
    Dark,
    Solid,
    Gradient
}

public enum GradientDirection
{
    Vertical,
    Horizontal,
    Diagonal
}

public sealed record ThemeChoice(ThemeMode Mode, ThemeColor ColorA, ThemeColor ColorB, GradientDirection Direction)
{
    public const float HueStep = 15f;
    public const float BrightnessStep = 0.04f;

    public static readonly ThemeChoice LithiumDark = new(ThemeMode.Dark, ThemeColor.FromHex("0F1F3D"), ThemeColor.FromHex("4B1F7A"), GradientDirection.Vertical);

    public static readonly IReadOnlyList<ThemeColor> Swatches = new[]
    {
        "0B0D12", "0F1F3D", "1E4FA8", "0F5E63", "1B6B3A", "F2C14E", "C8501E", "8E1B2B", "D65A8A", "4B1F7A", "5A6379", "F4F1EC"
    }.Select(hex => ThemeColor.FromHex(hex)).ToArray();

    public static (ThemeChoice Choice, string? Problem) Read(string? mode, string? colorA, string? colorB, string? direction)
    {
        var hasColorA = ThemeColor.TryParse(colorA, out var first);
        var hasColorB = ThemeColor.TryParse(colorB, out var second);
        if (!TryRead<ThemeMode>(mode, out var chosen) || chosen == ThemeMode.Off)
        {
            return (LithiumDark, "the theme mode is not known");
        }

        var hasDirection = TryRead<GradientDirection>(direction, out var way);
        var problem = chosen != ThemeMode.Dark && !hasColorA ? "color A is not a color such as #0F1F3D"
            : chosen == ThemeMode.Gradient && !hasColorB ? "color B is not a color such as #4B1F7A"
            : chosen == ThemeMode.Gradient && !hasDirection ? "the gradient direction is not known"
            : null;
        return (new ThemeChoice(
            problem is null ? chosen : ThemeMode.Dark,
            hasColorA ? first : LithiumDark.ColorA,
            hasColorB ? second : LithiumDark.ColorB,
            hasDirection ? way : LithiumDark.Direction), problem);
    }

    public ThemeChoice WithoutUnusedColors() => Mode switch
    {
        ThemeMode.Gradient => this,
        ThemeMode.Solid => LithiumDark with { Mode = Mode, ColorA = ColorA },
        _ => LithiumDark with { Mode = Mode }
    };

    public ThemeChoice WithColor(bool isSecond, ThemeColor color) => isSecond ? this with { ColorB = color } : this with { ColorA = color };

    public ThemeColor ColorOf(bool isSecond) => isSecond ? ColorB : ColorA;

    private static bool TryRead<T>(string? text, out T value)
        where T : struct, Enum =>
        Enum.TryParse(text?.Trim(), ignoreCase: true, out value) && Enum.IsDefined(value) && !int.TryParse(text, out _);
}
