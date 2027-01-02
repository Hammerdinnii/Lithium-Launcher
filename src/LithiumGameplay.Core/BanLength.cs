namespace LithiumGameplay;

public sealed record BanLength(string Title, int Minutes)
{
    public static IReadOnlyList<BanLength> Choices { get; } = new BanLength[] { new("15m", 15), new("1h", 60), new("24h", 24 * 60), new("7d", 7 * 24 * 60) };

    public static string Describe(int minutes) => minutes switch
    {
        _ when minutes % 1440 == 0 && minutes > 1440 => $"{minutes / 1440} days",
        _ when minutes % 60 == 0 => minutes == 60 ? "1 hour" : $"{minutes / 60} hours",
        _ => minutes == 1 ? "1 minute" : $"{minutes} minutes"
    };
}
