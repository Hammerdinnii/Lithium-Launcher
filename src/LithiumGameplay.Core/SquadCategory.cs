using System.Globalization;

namespace LithiumGameplay;

public static class SquadCategory
{
    public const string Solo = "solo";
    public const string Duo = "duo";
    public const string Trio = "trio";
    public const string Squad = "squad";

    public static IReadOnlyList<string> All { get; } = new[] { Solo, Duo, Trio, Squad };

    public static string? Of(int players) => players switch
    {
        < 1 => null,
        1 => Solo,
        2 => Duo,
        3 => Trio,
        _ => Squad
    };

    public static string TitleOf(string category) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(category);
}
