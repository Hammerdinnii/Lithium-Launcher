using System.Globalization;
using static LithiumGameplay.LithiumFeatureRegistry;

namespace LithiumGameplay;

public enum StaffPart
{
    Button,
    Choice,
    Value,
    Input
}

public sealed record StaffControl(string Feature, StaffPart Part, Func<string> Text, Action? Press = null, Func<bool>? IsChosen = null, Action<string>? Submit = null);

public sealed record StaffRow(IReadOnlyList<StaffControl> Controls);

// A status is shown above the buttons. Every other message goes below them, so a button never moves away between its two presses.
public sealed record StaffCard(string Title, Func<string> Message, IReadOnlyList<StaffRow> Rows, bool IsStatus = false);

public sealed record StaffPanel(string Feature, string Title, Func<bool> IsExpanded, Action Toggle, IReadOnlyList<StaffCard> Cards);

// Describes the panels without drawing them. Whatever the role may not use is not in the answer at all.
public static class StaffPanels
{
    public const string ModTitle = "Lithium Moderation Panel";
    public const string AdminTitle = "Lithium Admin / Dev Panel";
    public const string PressAgain = "Press Again";

    public static IReadOnlyList<StaffPanel> Build(StaffDesk desk) => new[] { BuildModPanel(desk), BuildAdminPanel(desk) }
        .Where(panel => desk.CanUse(panel.Feature))
        .Select(panel => panel with { Cards = panel.Cards.Select(card => OnlyAllowed(desk, card)).Where(card => card.Rows.Count > 0).ToArray() })
        .ToArray();

    private static StaffCard OnlyAllowed(StaffDesk desk, StaffCard card) => card with
    {
        Rows = card.Rows
            .Select(row => new StaffRow(row.Controls.Where(control => desk.CanUse(control.Feature)).ToArray()))
            .Where(row => row.Controls.Count > 0)
            .ToArray()
    };

    private static StaffPanel BuildModPanel(StaffDesk desk) => new(ModPanel, ModTitle, () => desk.State.IsModPanelExpanded, desk.ToggleModPanel, new[]
    {
        Card(desk, "Live Server", StaffArea.ModServer, Row(Button(ModStatus, "Refresh", desk.RefreshModStatus))),
        Card(desk, "Player", StaffArea.ModPlayer, PlayerRows(desk, StaffArea.ModPlayer, WarnPlayer, TempBanPlayer).Concat(new[]
        {
            Row(BanLength.Choices.Select(length => new StaffControl(TempBanPlayer, StaffPart.Choice, () => length.Title, () => desk.Choose(length), () => desk.Length == length)).ToArray()),
            Row(Confirmed(desk, WarnPlayer, WarnPlayer, () => "Warn Player", desk.Warn), Confirmed(desk, TempBanPlayer, TempBanPlayer, () => $"Temp Ban {desk.Length.Title}", desk.TempBan))
        }).ToArray()),
        Card(desk, "Room & Leaderboard", StaffArea.ModRoom,
            Row(new StaffControl(UnlistRoom, StaffPart.Value, () => desk.Room is { } room ? $"You are in {room.Name ?? $"room {room.Id}"}" : "Current room unknown")),
            Row(Confirmed(desk, UnlistRoom, UnlistRoom, () => "Unlist Current Custom Room", desk.Unlist)),
            Row(Confirmed(desk, ClearScore, ClearScore, () => "Clear Cheated Leaderboard Entry", desk.ClearPlayerScore)))
    });

    private static StaffPanel BuildAdminPanel(StaffDesk desk) => new(AdminPanel, AdminTitle, () => desk.State.IsAdminPanelExpanded, desk.ToggleAdminPanel, new[]
    {
        Card(desk, "Server Status", StaffArea.AdminServer, Row(Button(AdminStatus, "Refresh", desk.RefreshAdminStatus))),
        Card(desk, "Economy & Wardrobe", StaffArea.AdminEconomy,
            Row(Button(GrantTokens, "+500 Tokens", () => desk.GiveTokens(500)), Button(GrantTokens, "+5,000 Tokens", () => desk.GiveTokens(5000))),
            Row(new StaffControl(GrantItem, StaffPart.Input, () => "Search items", Submit: desk.SearchItems)),
            Cycler(GrantItem, () => desk.Item?.Name ?? "No item chosen", desk.PreviousItem, desk.NextItem),
            Row(Button(GrantItem, "Grant Item", desk.GiveItem))),
        Card(desk, "Rewards & Testing", StaffArea.AdminRewards,
            Row(Button(ResetDailyCap, "Reset My Daily Box Cap", desk.ResetBoxCap)),
            Cycler(SetSpotlight, () => desk.Activity.Title, () => desk.MoveActivity(-1), () => desk.MoveActivity(1)),
            Row(Confirmed(desk, SetSpotlight, SetSpotlight, () => "Apply Spotlight", desk.ApplySpotlight)),
            Row(Confirmed(desk, ClearOwnScores, ClearOwnScores, () => "Clear My Test Leaderboards", desk.ClearMyScores))),
        Card(desk, "Leaderboard Checks", StaffArea.AdminScores, Row(
            new StaffControl(CountHeldScores, StaffPart.Value, () => $"Quarantined Scores: {desk.HeldScores?.ToString(CultureInfo.InvariantCulture) ?? "?"}"),
            Button(CountHeldScores, "Refresh", desk.RefreshHeldScores))),
        Card(desk, "Permanent Ban", StaffArea.AdminBan, PlayerRows(desk, StaffArea.AdminBan, BanPlayer).Append(
            Row(Confirmed(desk, BanPlayer, BanPlayer, () => "Perm Ban", desk.Ban), Confirmed(desk, BanPlayer, StaffDesk.UnbanButton, () => "Unban", desk.Unban))).ToArray()),
        Card(desk, "Emergency & Client", StaffArea.AdminSignUps,
            Row(Confirmed(desk, ToggleSignUps, ToggleSignUps, () => desk.AreSignUpsPaused switch { true => "Resume Public Sign-Ups", false => "Pause Public Sign-Ups", _ => "Pause / Resume Public Sign-Ups" }, desk.SwitchSignUps)),
            Row(new StaffControl(DevDiagnostics, StaffPart.Button, () => $"Dev Diagnostics Overlay: {(desk.HasDiagnostics ? "On" : "Off")}", desk.SwitchDiagnostics)))
    });

    private static IEnumerable<StaffRow> PlayerRows(StaffDesk desk, StaffArea area, params string[] users)
    {
        var feature = users.FirstOrDefault(desk.CanUse) ?? users[0];
        yield return Cycler(feature, () => desk.Targets.Chosen is { } player ? $"@{player.Username} ({desk.Targets.Position}/{desk.Targets.Count})" : "No player chosen", () => desk.MovePlayer(-1), () => desk.MovePlayer(1));
        yield return Row(
            new StaffControl(FindPlayers, StaffPart.Input, () => "Search by username", Submit: text => desk.Search(area, text)),
            Button(FindPlayers, "In This Room", () => desk.FindPlayersHere(area)));
        yield return Cycler(feature, () => desk.Reason, () => desk.MoveReason(-1), () => desk.MoveReason(1));
    }

    private static StaffCard Card(StaffDesk desk, string title, StaffArea area, params StaffRow[] rows) =>
        new(title, () => desk.MessageOf(area), rows, area is StaffArea.ModServer or StaffArea.AdminServer);

    private static StaffRow Row(params StaffControl[] controls) => new(controls);

    private static StaffRow Cycler(string feature, Func<string> value, Action previous, Action next) =>
        Row(Button(feature, "Previous", previous), new StaffControl(feature, StaffPart.Value, value), Button(feature, "Next", next));

    private static StaffControl Button(string feature, string text, Action press) => new(feature, StaffPart.Button, () => text, press);

    private static StaffControl Confirmed(StaffDesk desk, string feature, string button, Func<string> text, Action press) =>
        new(feature, StaffPart.Button, () => desk.IsWaitingFor(button) ? PressAgain : text(), press);
}
