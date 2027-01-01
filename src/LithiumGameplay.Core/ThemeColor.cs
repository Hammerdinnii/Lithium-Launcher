using System.Globalization;

namespace LithiumGameplay;

public readonly record struct ThemeColor(float Red, float Green, float Blue, float Alpha = 1f)
{
    public static readonly ThemeColor White = new(1f, 1f, 1f);

    public float Value => Math.Max(Red, Math.Max(Green, Blue));

    public float Saturation => Value <= 0f ? 0f : (Value - Math.Min(Red, Math.Min(Green, Blue))) / Value;

    public double Luminance => 0.2126 * Linear(Red) + 0.7152 * Linear(Green) + 0.0722 * Linear(Blue);

    public static ThemeColor FromHex(string hex, float alpha = 1f)
    {
        var number = uint.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new ThemeColor((number >> 16 & 255) / 255f, (number >> 8 & 255) / 255f, (number & 255) / 255f, alpha);
    }

    public static ThemeColor Blend(ThemeColor from, ThemeColor to, float amount) => new(
        from.Red + (to.Red - from.Red) * amount,
        from.Green + (to.Green - from.Green) * amount,
        from.Blue + (to.Blue - from.Blue) * amount,
        from.Alpha + (to.Alpha - from.Alpha) * amount);

    public ThemeColor Times(ThemeColor other) => new(Red * other.Red, Green * other.Green, Blue * other.Blue, Alpha * other.Alpha);

    public double ContrastWith(ThemeColor other)
    {
        var (one, two) = (Luminance, other.Luminance);
        return (Math.Max(one, two) + 0.05) / (Math.Min(one, two) + 0.05);
    }

    public bool Matches(ThemeColor other, float tolerance = 0.002f) =>
        Math.Abs(Red - other.Red) <= tolerance
        && Math.Abs(Green - other.Green) <= tolerance
        && Math.Abs(Blue - other.Blue) <= tolerance
        && Math.Abs(Alpha - other.Alpha) <= tolerance;

    public string ToHex() => $"#{Channel(Red):X2}{Channel(Green):X2}{Channel(Blue):X2}";

    private static int Channel(float value) => (int)Math.Round(Math.Clamp(value, 0f, 1f) * 255f);

    private static double Linear(float value) => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
}
