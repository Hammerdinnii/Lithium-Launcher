using RRUI.Theme;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using ThemeButton = RRUI.Theme.ButtonPalette;

namespace LithiumGameplay;

internal static class ThemePalette
{
    public static (Palette Palette, int Changed, int Kept) Create(Palette light, MenuColors theme)
    {
        var copy = Object.Instantiate(light.Cast<Object>()).Cast<Palette>();
        copy.name = "Palette_Lithium";
        copy.hideFlags = HideFlags.HideAndDontSave;
        var (changed, kept) = (0, 0);

        foreach (var item in copy.backgroundColorPalettes)
        {
            var role = item.backgroundColorPaletteType.ToString();
            var before = From(item.color);
            var keys = From(item.gradient);
            var (after, gradient) = theme.Background(role, before, keys);
            if (!gradient.SequenceEqual(keys))
            {
                item.gradient.colorKeys = To(gradient, item.gradient.colorKeys);
            }

            item.color = To(after);
            Count(before != after || !gradient.SequenceEqual(keys));
        }

        foreach (var item in copy.foregroundColorPalettes)
        {
            var before = From(item.color);
            var after = theme.Text(before);
            item.color = To(after);
            Count(before != after);
        }

        foreach (var item in copy.tilerPaletteItems)
        {
            var before = (Tint: From(item.tilerPalette.tintColor), Background: From(item.tilerPalette.backgroundColor));
            var after = theme.Pattern(item.tilerPaletteType.ToString(), before.Tint, before.Background);
            (item.tilerPalette.tintColor, item.tilerPalette.backgroundColor) = (To(after.Tint), To(after.Background));
            Count(before != after);
        }

        foreach (var item in copy.buttonPalettes)
        {
            Restyle(item.buttonPalette);
        }

        foreach (var item in copy.togglePalettes)
        {
            Restyle(item.togglePalette.inactiveButtonPalette);
            Restyle(item.togglePalette.activeButtonPalette);
        }

        foreach (var item in copy.makerPenToolPalettes)
        {
            Restyle(item.makerPenToolPalette.buttonPalette);
        }

        foreach (var item in copy.inputFieldPalettes)
        {
            var colors = item.inputFieldPalette;
            var before = new FieldColors(From(colors.backgroundColor), From(colors.foregroundColor), From(colors.placeholderColor));
            var after = theme.Field(before);
            (colors.backgroundColor, colors.foregroundColor, colors.placeholderColor) = (To(after.Surface), To(after.Text), To(after.Hint));
            Count(before != after);
        }

        foreach (var item in copy.dropdownPalettes)
        {
            var colors = item.dropdownPalette;
            var before = new FieldColors(From(colors.backgroundColor), From(colors.foregroundColor), From(colors.foregroundColor));
            var after = theme.Field(before);
            (colors.backgroundColor, colors.foregroundColor) = (To(after.Surface), To(after.Text));
            Count(before != after);
        }

        foreach (var item in copy.sliderPalettes)
        {
            var colors = item.sliderPalette;
            var line = new[] { From(colors.sliderColor) };
            var before = new ControlColors(From(colors.handleColor), From(colors.colorBlock), From(colors.textColor), line);
            var after = theme.Slider(before);
            if (after != before)
            {
                colors.colorBlock = To(after.SurfaceTints, colors.colorBlock);
                colors.textColor = To(after.Content);
                colors.sliderColor = To(theme.Text(line[0]));
            }

            Count(before != after);
        }

        return (copy, changed, kept);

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
                MenuColors.IsColored(From(button.backgroundGradients.normalGradient)));
            var after = theme.Control(before);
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
