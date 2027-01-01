namespace LithiumGameplay;

public sealed record ThemePreset(string Name, ThemeMode Mode, ThemeColor ColorA, ThemeColor ColorB, GradientDirection Direction);

public static class ThemePresets
{
    public const string CustomName = "Custom";

    public static readonly IReadOnlyList<ThemePreset> All = new[]
    {
        new ThemePreset("Lithium Dark", ThemeMode.Dark, default, default, default),
        Solid("Midnight Blue", "0F1F3D"),
        Solid("Deep Purple", "2A1248"),
        Solid("Emerald", "08301F"),
        Solid("Crimson", "4A0E1C"),
        Gradient("Sunset Gradient", "4A1648", "8C331C", GradientDirection.Vertical),
        Gradient("Ocean Gradient", "0A2A5E", "0A5662", GradientDirection.Vertical),
        Gradient("Synthwave Gradient", "2B0F54", "98185A", GradientDirection.Diagonal),
        Gradient("Aurora Gradient", "0B4A42", "3A2478", GradientDirection.Horizontal)
    };

    public static ThemePreset? Find(ThemeChoice choice) => All.FirstOrDefault(preset => preset.Mode == choice.Mode && preset.Mode switch
    {
        ThemeMode.Solid => IsSame(preset.ColorA, choice.ColorA),
        ThemeMode.Gradient => IsSame(preset.ColorA, choice.ColorA) && IsSame(preset.ColorB, choice.ColorB) && preset.Direction == choice.Direction,
        _ => true
    });

    public static string NameOf(ThemeChoice choice) => Find(choice)?.Name ?? CustomName;

    public static ThemeChoice Next(ThemeChoice choice, int step)
    {
        var index = All.ToList().FindIndex(preset => preset == Find(choice));
        var next = index < 0 ? (step > 0 ? 0 : All.Count - 1) : ((index + step) % All.Count + All.Count) % All.Count;
        return Apply(All[next], choice);
    }

    public static ThemeChoice Apply(ThemePreset preset, ThemeChoice choice) => preset.Mode switch
    {
        ThemeMode.Solid => choice with { Mode = preset.Mode, ColorA = preset.ColorA },
        ThemeMode.Gradient => new ThemeChoice(preset.Mode, preset.ColorA, preset.ColorB, preset.Direction),
        _ => choice with { Mode = preset.Mode }
    };

    private static bool IsSame(ThemeColor one, ThemeColor two) => one.ToHex() == two.ToHex();

    private static ThemePreset Solid(string name, string color) =>
        new(name, ThemeMode.Solid, ThemeColor.FromHex(color), default, default);

    private static ThemePreset Gradient(string name, string first, string second, GradientDirection direction) =>
        new(name, ThemeMode.Gradient, ThemeColor.FromHex(first), ThemeColor.FromHex(second), direction);
}
