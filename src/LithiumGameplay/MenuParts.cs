using RRUI.Theme;
using UnityEngine.UI;
using ThemeSignal = ENNMDECGGLP;

namespace LithiumGameplay;

internal static class MenuParts
{
    public static void ApplyPalette() => ThemeSignal.HCHAKBIHMDB?.Invoke(ThemeSignal.IEAKFNMKJLP);

    public static List<PaletteTheme> FindRoots()
    {
        var roots = new List<PaletteTheme>();
        if (ThemeSignal.HCHAKBIHMDB is { } signal)
        {
            foreach (var listener in signal.GetInvocationList())
            {
                if (listener.Target?.TryCast<PaletteTheme>() is { } root && root != null && root.isActiveAndEnabled)
                {
                    roots.Add(root);
                }
            }
        }

        return roots;
    }

    public static List<Graphic> FindThemedGraphics()
    {
        var found = new Dictionary<int, Graphic>();
        foreach (var root in FindRoots())
        {
            foreach (var part in root.GetComponentsInChildren<PaletteThemeReference>())
            {
                AddGraphics(part, Add);
            }
        }

        return found.Values.ToList();

        void Add(Graphic? graphic)
        {
            if (graphic != null)
            {
                found[graphic.GetInstanceID()] = graphic;
            }
        }
    }

    private static void AddGraphics(PaletteThemeReference part, Action<Graphic?> add)
    {
        if (part.TryCast<SurfaceTheme>() is { } surface)
        {
            add(surface.image);
        }
        else if (part.TryCast<GraphicTheme>() is { } content)
        {
            add(content.useGraphicOverride ? content.graphicOverride : content.graphic);
        }
        else if (part.TryCast<ButtonThemeBase>() is { } button)
        {
            add(button.useSurfaceOverride ? button.surfaceOverride : button.surface);
            if ((button.useGraphicsOverride ? button.graphicsOverride : button.graphics) is { } graphics)
            {
                foreach (var graphic in graphics)
                {
                    add(graphic);
                }
            }
        }
        else if (part.TryCast<InputFieldTheme>() is { } field)
        {
            add(field.useSurfaceOverride ? field.surfaceOverride : field.surface);
            add(field.inputField?.textComponent);
            add(field.inputField?.placeholder);
        }
        else if (part.TryCast<DropdownTheme>() is { } dropdown)
        {
            add(dropdown.useSurfaceOverride ? dropdown.surfaceOverride : dropdown.surface);
        }
        else if (part.TryCast<SliderTheme>() is { } slider)
        {
            add(slider.sliderImage);
            add(slider.fillImage);
            add(slider.handleImage);
        }
    }
}
