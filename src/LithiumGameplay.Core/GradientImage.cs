namespace LithiumGameplay;

public static class GradientImage
{
    public const int Size = 128;

    public static ThemeColor ColorAt(ThemeColor first, ThemeColor second, GradientDirection direction, float right, float down) =>
        ThemeColor.Blend(first, second, Math.Clamp(direction switch
        {
            GradientDirection.Horizontal => right,
            GradientDirection.Diagonal => (right + down) / 2f,
            _ => down
        }, 0f, 1f));

    public static ThemeColor[] Pixels(ThemeColor first, ThemeColor second, GradientDirection direction, int size = Size)
    {
        var pixels = new ThemeColor[size * size];
        for (var index = 0; index < pixels.Length; index++)
        {
            var (fromLeft, fromBottom) = (index % size, index / size);
            pixels[index] = ColorAt(first, second, direction, fromLeft / (size - 1f), 1f - fromBottom / (size - 1f));
        }

        return pixels;
    }
}
