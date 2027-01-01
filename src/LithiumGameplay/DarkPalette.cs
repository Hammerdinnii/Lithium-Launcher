using RRUI.Theme;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using ThemeButton = RRUI.Theme.ButtonPalette;

namespace LithiumGameplay;

internal static class DarkPalette
{
    public static (Palette Palette, int Changed, int Kept) Create(Palette light)
    {
        var dark = Object.Instantiate(light.Cast<Object>()).Cast<Palette>();
        dark.name = "Palette_LithiumDark";
        dark.hideFlags = HideFlags.HideAndDontSave;
        var (changed, kept) = (0, 0);

        foreach (var item in dark.backgroundColorPalettes)
        {
            var role = item.backgroundColorPaletteType.ToString();
            var before = From(item.color);
            var keys = From(item.gradient);
            var (after, gradient) = DarkTheme.Background(role, before, keys);
            if (!gradient.SequenceEqual(keys))
            {
                item.gradient.colorKeys = To(gradient, item.gradient.colorKeys);
            }

            item.color = To(after);
            Count(before != after || !gradient.SequenceEqual(keys));
        }

        foreach (var item in dark.foregroundColorPalettes)
        {
            var before = From(item.color);
            var after = DarkTheme.Text(before);
            item.color = To(after);
            Count(before != after);
        }

        foreach (var item in dark.tilerPaletteItems)
        {
            var before = (Tint: From(item.tilerPalette.tintColor), Background: From(item.tilerPalette.backgroundColor));
            var after = DarkTheme.Pattern(item.tilerPaletteType.ToString(), before.Tint, before.Background);
            (item.tilerPalette.tintColor, item.tilerPalette.backgroundColor) = (To(after.Tint), To(after.Background));
            Count(before != after);
        }

        foreach (var item in dark.buttonPalettes)
        {
            Restyle(item.buttonPalette);
        }

        foreach (var item in dark.togglePalettes)
        {
            Restyle(item.togglePalette.inactiveButtonPalette);
            Restyle(item.togglePalette.activeButtonPalette);
        }

        foreach (var item in dark.makerPenToolPalettes)
        {
            Restyle(item.makerPenToolPalette.buttonPalette);
        }

        foreach (var item in dark.inputFieldPalettes)
        {
            var colors = item.inputFieldPalette;
            var before = new FieldColors(From(colors.backgroundColor), From(colors.foregroundColor), From(colors.placeholderColor));
            var after = DarkTheme.Field(before);
            (colors.backgroundColor, colors.foregroundColor, colors.placeholderColor) = (To(after.Surface), To(after.Text), To(after.Hint));
            Count(before != after);
        }

        foreach (var item in dark.dropdownPalettes)
        {
            var colors = item.dropdownPalette;
            var before = new FieldColors(From(colors.backgroundColor), From(colors.foregroundColor), From(colors.foregroundColor));
            var after = DarkTheme.Field(before);
            (colors.backgroundColor, colors.foregroundColor) = (To(after.Surface), To(after.Text));
            Count(before != after);
        }

        foreach (var item in dark.sliderPalettes)
        {
            var colors = item.sliderPalette;
            var line = new[] { From(colors.sliderColor) };
            var before = new ControlColors(From(colors.handleColor), From(colors.colorBlock), From(colors.textColor), line);
            var after = DarkTheme.Slider(before);
            if (after != before)
            {
                colors.colorBlock = To(after.SurfaceTints, colors.colorBlock);
                colors.textColor = To(after.Content);
                colors.sliderColor = To(DarkTheme.Text(line[0]));
            }

            Count(before != after);
        }

        return (dark, changed, kept);

        void Count(bool isChanged)
        {
            if (isChanged)
            {
                changed++;
            }
            else
            {
                kept++;
            }
        }

        void Restyle(ThemeButton button)
        {
            var before = new ControlColors(
                From(button.backgroundColor),
                From(button.backgroundTints),
                From(button.foregroundColor),
                From(button.foregroundTints),
                DarkTheme.IsColored(From(button.backgroundGradients.normalGradient)));
            var after = DarkTheme.Control(before);
            if (after != before)
            {
                button.backgroundColor = To(after.Surface);
                button.backgroundTints = To(after.SurfaceTints, button.backgroundTints);
                button.foregroundColor = To(after.Content);
                button.foregroundTints = To(after.ContentTints, button.foregroundTints);
            }

            Count(after != before);
        }
    }

    public static ThemeColor From(Color color) => new(color.r, color.g, color.b, color.a);

    public static Color To(ThemeColor color) => new(color.Red, color.Green, color.Blue, color.Alpha);

    public static ThemeColor[] From(Gradient gradient) => gradient.colorKeys.Select(key => From(key.color)).ToArray();

    public static GradientColorKey[] To(IReadOnlyList<ThemeColor> colors, IEnumerable<GradientColorKey> keys) =>
        keys.Select((key, index) => new GradientColorKey(To(colors[index]), key.time)).ToArray();

    private static ThemeColor[] From(ColorBlock tints) => new[]
    {
        From(tints.normalColor), From(tints.highlightedColor), From(tints.pressedColor), From(tints.selectedColor), From(tints.disabledColor)
    };

    private static ColorBlock To(IReadOnlyList<ThemeColor> tints, ColorBlock block)
    {
        block.normalColor = To(tints[0]);
        block.highlightedColor = To(tints[1]);
        block.pressedColor = To(tints[2]);
        block.selectedColor = To(tints[3]);
        block.disabledColor = To(tints[4]);
        return block;
    }
}
