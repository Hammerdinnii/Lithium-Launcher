namespace LithiumGameplay;

public enum HudTone
{
    Heading,
    Normal,
    Accent,
    Muted,
    Clock,
    Switch
}

public enum HudAction
{
    None,
    MenuTheme,
    AutoTimer
}

public sealed record HudLine(string Text, HudTone Tone = HudTone.Normal, HudAction Action = HudAction.None);

public sealed record HudKeys(string Toggle, string Timer, string Reset, string Theme, string AutoTimer, string Finish);

public static class HudContent
{
    private const int RowLength = 46;
    private const int SmallRowLength = 56;
    private const int MaxRows = 3;

    public const string ExtremeNote = "Shown for information. This add-on does not change enemies.";

    public static IReadOnlyList<HudLine> Build(GameplayConfig? config, CurrentRoom? room, SpeedrunTimer speedrun, HudKeys keys, bool hasMenuTheme, string rankLine = "")
    {
        var lines = new List<HudLine> { new("LithiumRR", HudTone.Heading) };
        if (config is null)
        {
            Add(lines, "Live info is not available right now.", HudTone.Muted);
        }
        else
        {
            AddServer(lines, config);
            AddRoom(lines, config, room);
        }

        AddTimer(lines, config, room, speedrun.Clock);
        AddSpeedrun(lines, speedrun, keys, rankLine);
        lines.Add(new HudLine($"Auto speedrun timer: {(speedrun.IsOn ? "on" : "off")}   ({keys.AutoTimer} or click here)", HudTone.Switch, HudAction.AutoTimer));
        lines.Add(new HudLine($"Menu theme: {(hasMenuTheme ? "on" : "off")}   ({keys.Theme} or click here)", HudTone.Switch, HudAction.MenuTheme));
        lines.Add(new HudLine($"{keys.Timer} start or stop   {keys.Reset} reset   {keys.Toggle} hide", HudTone.Muted));
        return lines;
    }

    private static void Add(List<HudLine> lines, string text, HudTone tone = HudTone.Normal)
    {
        var length = tone == HudTone.Muted ? SmallRowLength : RowLength;
        var rest = text;
        for (var row = 1; rest.Length > length; row++)
        {
            if (row == MaxRows)
            {
                rest = GameText.Clean(rest, length)!;
                break;
            }

            var space = rest.LastIndexOf(' ', length);
            var end = space > length / 2 ? space : length;
            lines.Add(new HudLine(rest[..end], tone));
            rest = rest[end..].TrimStart();
        }

        lines.Add(new HudLine(rest, tone));
    }

    private static void AddServer(List<HudLine> lines, GameplayConfig config)
    {
        if (config.Season is { } season)
        {
            Add(lines, $"Season {season.Id}");
        }

        if (config.DoubleTokens)
        {
            Add(lines, "Double tokens are on", HudTone.Accent);
        }

        if (config.ExtremeQuestWeekend)
        {
            Add(lines, "Extreme quest weekend is on", HudTone.Accent);
        }

        foreach (var item in config.ActiveEvents.Take(2))
        {
            Add(lines, $"Event: {item.Title}", HudTone.Accent);
        }

        if (config.Spotlight is { } spotlight)
        {
            Add(lines, $"Spotlight: {spotlight}", HudTone.Accent);
        }

        if (config.Headline is { } headline)
        {
            Add(lines, $"News: {headline.Title}");
        }
    }

    private static void AddRoom(List<HudLine> lines, GameplayConfig config, CurrentRoom? room)
    {
        if (config.FindActiveMutator(room) is { } mutator)
        {
            Add(lines, mutator.Title, HudTone.Accent);
            if (mutator.Kind == MutatorKind.Extreme)
            {
                Add(lines, ExtremeNote, HudTone.Muted);
            }
            else if (mutator.Description is { } description)
            {
                Add(lines, description, HudTone.Muted);
            }
        }
        else if (config.FindRankedRoom(room) is { } ranked)
        {
            Add(lines, $"Ranked room: {ranked.ModeTitle}", HudTone.Accent);
        }
    }

    private static void AddSpeedrun(List<HudLine> lines, SpeedrunTimer speedrun, HudKeys keys, string rankLine)
    {
        if (speedrun.Activity is not { } activity)
        {
            if (speedrun.Place is { } place)
            {
                Add(lines, $"Scene: {place.Title}", HudTone.Muted);
            }

            return;
        }

        lines.Add(new HudLine($"PB: {(speedrun.Best is { } best ? GameText.LongClock(best) : "none yet")}   {activity.Title}", HudTone.Accent));
        if (speedrun.Result is { } result)
        {
            Add(lines, $"{Describe(result)} {keys.Finish} again to undo.", HudTone.Muted);
        }
        else if (speedrun.IsStarting)
        {
            Add(lines, "The time starts when you are in the room.", HudTone.Muted);
        }
        else if (speedrun.CanFinish)
        {
            Add(lines, $"{keys.Finish} finish the run and save your time", HudTone.Muted);
        }

        if (rankLine.Length > 0)
        {
            Add(lines, rankLine, HudTone.Accent);
        }
    }

    private static string Describe(RunResult result) => result switch
    {
        { IsBest: false, Previous: { } best } => $"{GameText.LongClock(result.Time - best)} behind your best.",
        { IsBest: false } => "This time does not count.",
        { IsSaved: false } => "New best, but it could not be saved to the file.",
        { Previous: { } best } => $"New best! {GameText.LongClock(best - result.Time)} faster.",
        _ => "Your first time is saved."
    };

    private static void AddTimer(List<HudLine> lines, GameplayConfig? config, CurrentRoom? room, MatchTimer timer)
    {
        var target = config?.FindRankedRoom(room)?.Par is { } par ? $"   par {GameText.ShortClock(par)}"
            : config?.FindActiveMutator(room)?.MatchLength is { } length ? $"   match {GameText.ShortClock(length)}"
            : "";
        lines.Add(new HudLine($"{GameText.Clock(timer.Elapsed)}{(timer.IsRunning || !timer.HasTime ? "" : "   stopped")}{target}", HudTone.Clock));
    }
}
