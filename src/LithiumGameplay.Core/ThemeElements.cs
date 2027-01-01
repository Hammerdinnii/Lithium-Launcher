namespace LithiumGameplay;

public enum ElementKind
{
    Themed,
    Picture,
    Mask,
    Invisible,
    Legacy3D,
    Unthemed
}

public readonly record struct ElementFacts(
    bool HasThemePart,
    bool IsPicture = false,
    bool IsMask = false,
    bool IsInsideLegacyButton = false,
    bool IsInsideMenuRoot = true,
    float Alpha = 1f);

public static class ThemeElements
{
    public static ElementKind Classify(ElementFacts facts) =>
        facts.IsInsideLegacyButton || !facts.IsInsideMenuRoot ? ElementKind.Legacy3D
        : facts.IsPicture ? ElementKind.Picture
        : facts.IsMask ? ElementKind.Mask
        : facts.Alpha <= MenuColors.InvisibleAlpha ? ElementKind.Invisible
        : facts.HasThemePart ? ElementKind.Themed
        : ElementKind.Unthemed;
}
