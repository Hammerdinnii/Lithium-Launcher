using System.Globalization;

namespace LithiumGameplay;

public readonly record struct ThemeColor(float Red, float Green, float Blue, float Alpha = 1f)
{
    public static readonly ThemeColor White = new(1f, 1f, 1f);

    private const float MinTurnSaturation = 0.08f;
    private const float NewSaturation = 0.55f;
    private const float MinLightness = 0.04f;
    private const float MaxLightness = 0.96f;

    public float Value => Math.Max(Red, Math.Max(Green, Blue));

    public float Saturation => Value <= 0f ? 0f : (Value - Math.Min(Red, Math.Min(Green, Blue))) / Value;

    public float Hue
    {
        get
        {
            var range = Value - Math.Min(Red, Math.Min(Green, Blue));
            var turn = range <= 0f ? 0f
                : Value == Red ? (Green - Blue) / range
                : Value == Green ? (Blue - Red) / range + 2f
                : (Red - Green) / range + 4f;
            return (turn < 0f ? turn + 6f : turn) * 60f;
        }
    }

    public double Luminance => 0.2126 * Linear(Red) + 0.7152 * Linear(Green) + 0.0722 * Linear(Blue);

    public static ThemeColor FromHex(string hex, float alpha = 1f)
    {
        var number = uint.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new ThemeColor((number >> 16 & 255) / 255f, (number >> 8 & 255) / 255f, (number & 255) / 255f, alpha);
    }

    public static bool TryParse(string? text, out ThemeColor color)
    {
        var hex = text?.Trim() ?? "";
        hex = hex.StartsWith('#') ? hex[1..] : hex;
        var isColor = hex.Length == 6 && hex.All(Uri.IsHexDigit);
        color = isColor ? FromHex(hex) : default;
        return isColor;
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

    public ThemeColor BrightenedAgainst(ThemeColor surface, double contrast)
    {
        if (IsEnough(this) || Value <= 0f)
        {
            return this;
        }

        var (start, white) = (this, White with { Alpha = Alpha });
        var full = new ThemeColor(Red / Value, Green / Value, Blue / Value, Alpha);
        var (low, high) = (0f, 2f);
        for (var step = 0; step < 16; step++)
        {
            var middle = (low + high) / 2f;
            (low, high) = IsEnough(At(middle)) ? (low, middle) : (middle, high);
        }

        return At(high);

        ThemeColor At(float amount) => amount <= 1f ? Blend(start, full, amount) : Blend(full, white, amount - 1f);

        bool IsEnough(ThemeColor color) => color.Luminance >= surface.Luminance && color.ContrastWith(surface) >= contrast;
    }

    public ThemeColor DarkenedAgainst(ThemeColor surface, double contrast)
    {
        if (IsEnough(this))
        {
            return this;
        }

        var (start, black) = (this, new ThemeColor(0f, 0f, 0f, Alpha));
        var (low, high) = (0f, 1f);
        for (var step = 0; step < 16; step++)
        {
            var middle = (low + high) / 2f;
            (low, high) = IsEnough(Blend(start, black, middle)) ? (low, middle) : (middle, high);
        }

        return Blend(start, black, high);

        bool IsEnough(ThemeColor color) => color.Luminance <= surface.Luminance && color.ContrastWith(surface) >= contrast;
    }

    public ThemeColor WithLuminance(double luminance)
    {
        var white = White with { Alpha = Alpha };
        var full = Value <= 0f ? white : new ThemeColor(Red / Value, Green / Value, Blue / Value, Alpha);
        var (low, high) = (0f, 2f);
        for (var step = 0; step < 20; step++)
        {
            var middle = (low + high) / 2f;
            (low, high) = At(middle).Luminance >= luminance ? (low, middle) : (middle, high);
        }

        return At(high);

        ThemeColor At(float amount) => amount <= 1f ? full.Times(new ThemeColor(amount, amount, amount)) : Blend(full, white, amount - 1f);
    }

    public ThemeColor MixedInLight(ThemeColor layer, float amount)
    {
        return new ThemeColor(Mix(Red, layer.Red), Mix(Green, layer.Green), Mix(Blue, layer.Blue), Alpha);

        float Mix(float below, float above) => Encoded(Linear(below) * (1 - amount) + Linear(above) * amount);
    }

    public ThemeColor WithHueMovedBy(float degrees)
    {
        var (hue, saturation, lightness) = ToHsl();
        if (saturation < MinTurnSaturation)
        {
            (hue, saturation) = (0f, NewSaturation);
        }

        for (var turn = degrees; Math.Abs(turn) < 360f; turn += degrees)
        {
            var moved = FromHsl(hue + turn, saturation, lightness);
            if (moved.ToHex() != ToHex())
            {
                return moved;
            }
        }

        return this;
    }

    public ThemeColor WithLightnessMovedBy(float amount)
    {
        var (hue, saturation, lightness) = ToHsl();
        return FromHsl(hue, saturation, Math.Clamp(lightness + amount, MinLightness, MaxLightness));
    }

    public bool Matches(ThemeColor other, float tolerance = 0.002f) =>
        Math.Abs(Red - other.Red) <= tolerance
        && Math.Abs(Green - other.Green) <= tolerance
        && Math.Abs(Blue - other.Blue) <= tolerance
        && Math.Abs(Alpha - other.Alpha) <= tolerance;

    public string ToHex() => $"#{Channel(Red):X2}{Channel(Green):X2}{Channel(Blue):X2}";

    private (float Hue, float Saturation, float Lightness) ToHsl()
    {
        var low = Math.Min(Red, Math.Min(Green, Blue));
        var (range, sum) = (Value - low, Value + low);
        return (Hue, range <= 0f ? 0f : range / (sum <= 1f ? sum : 2f - sum), sum / 2f);
    }

    private ThemeColor FromHsl(float hue, float saturation, float lightness)
    {
        var turn = (hue % 360f + 360f) % 360f / 30f;
        var strength = saturation * Math.Min(lightness, 1f - lightness);
        return FromHex(new ThemeColor(At(0f), At(8f), At(4f)).ToHex(), Alpha);

        float At(float offset)
        {
            var place = (offset + turn) % 12f;
            return lightness - strength * Math.Max(-1f, Math.Min(Math.Min(place - 3f, 9f - place), 1f));
        }
    }

    private static int Channel(float value) => (int)Math.Round(Math.Clamp(value, 0f, 1f) * 255f);

    private static float Encoded(double light) => (float)(light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055);

    private static double Linear(float value) => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
}
