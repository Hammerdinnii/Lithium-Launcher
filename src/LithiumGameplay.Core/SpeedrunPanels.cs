using System.Globalization;
using static LithiumGameplay.LithiumFeatureRegistry;

namespace LithiumGameplay;

public static class SpeedrunPanels
{
    public const string Title = "My Speedrun Ranks";

    private static readonly StaffSessionState Everybody = new();

    public static IReadOnlyList<StaffPanel> Build(SpeedrunDesk desk, LithiumFeatureRegistry? registry = null)
    {
        if (!(registry ?? Standard).IsFeatureVisible(SpeedrunRanks, Everybody))
        {
            return Array.Empty<StaffPanel>();
        }

        var choices = SquadCategory.All
            .Select(category => new StaffControl(SpeedrunRanks, StaffPart.Choice, () => SquadCategory.TitleOf(category), () => desk.Choose(category), () => desk.Category == category))
            .ToArray();
        var refresh = new StaffControl(SpeedrunRanks, StaffPart.Button, () => "Refresh", desk.Refresh);
        var card = new StaffCard("Global Ranks, All Time", () => Describe(desk), new StaffRow[] { new(choices), new(new[] { refresh }) }, IsStatus: true);
        return new StaffPanel[] { new(SpeedrunRanks, Title, () => desk.IsExpanded, desk.Toggle, new[] { card }) };
    }

    private static string Describe(SpeedrunDesk desk)
    {
        var lines = new List<string>();
        if (desk.Ranks is { } ranks)
        {
            lines.AddRange(SpeedrunTrack.All.Select(track => $"{track.Title}: {Describe(ranks.Find(track, desk.Category))}"));
            if (ranks.Waiting > 0)
            {
                lines.Add(ranks.Waiting == 1 ? "1 time is waiting for a check." : string.Create(CultureInfo.InvariantCulture, $"{ranks.Waiting} times are waiting for a check."));
            }
        }

        if (desk.Message.Length > 0)
        {
            lines.Add(desk.Message);
        }

        return string.Join('\n', lines);
    }

    private static string Describe(SpeedrunRank? best) => best switch
    {
        null => "no time yet",
        { Rank: { } rank, Entries: { } entries } => string.Create(CultureInfo.InvariantCulture, $"{GameText.LongClock(best.Time)}, #{rank} of {entries}"),
        { Rank: { } rank } => string.Create(CultureInfo.InvariantCulture, $"{GameText.LongClock(best.Time)}, #{rank}"),
        _ => GameText.LongClock(best.Time)
    };
}
