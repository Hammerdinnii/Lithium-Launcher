using System.Globalization;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Trust;

namespace LithiumLauncher.Core.Launch;

public enum GameProblemKind
{
    FilesMissing,
    LoaderFailed,
    ConnectorMissing,
    ConnectorFailed,
    ServerUnreachable,
    SteamVrMissing,
    VrNotReady,
    WindowsComponentMissing,
    Crashed
}

public sealed record GameEvidence
{
    public int? ExitCode { get; init; }

    public TimeSpan Uptime { get; init; }

    public bool ClosedEarly { get; init; }

    public GameProblemKind? LogFinding { get; init; }

    public bool LogMentionsVrTrouble { get; init; }

    public QuarantineReport? Missing { get; init; }

    public LaunchMode Mode { get; init; } = LaunchMode.Screen;

    public bool? SteamVrFound { get; init; }

    public bool? ServerReachable { get; init; }

    public bool IsStillRunning => ExitCode is null;
}

public sealed record GameProblem(GameProblemKind Kind, string Title, string Message)
{
    public static GameProblem Explain(GameEvidence evidence)
    {
        var kind = FindCause(evidence);
        return new GameProblem(
            kind,
            evidence.ClosedEarly ? "Rec Room closed right after it started" : "Rec Room ran into a problem",
            Describe(kind, evidence));
    }

    private static GameProblemKind FindCause(GameEvidence evidence)
    {
        if (evidence.Missing is not null)
        {
            return GameProblemKind.FilesMissing;
        }

        if (evidence.LogFinding is { } finding)
        {
            return finding;
        }

        if (evidence.ExitCode is { } code && unchecked((uint)code) is 0xC0000135 or 0xC0000139 or 0xC000007B)
        {
            return GameProblemKind.WindowsComponentMissing;
        }

        if (evidence.Mode == LaunchMode.VR && evidence.SteamVrFound == false)
        {
            return GameProblemKind.SteamVrMissing;
        }

        if (evidence.LogMentionsVrTrouble && evidence.Mode == LaunchMode.VR)
        {
            return GameProblemKind.VrNotReady;
        }

        if (evidence.ServerReachable == false)
        {
            return GameProblemKind.ServerUnreachable;
        }

        return evidence.Mode == LaunchMode.VR ? GameProblemKind.VrNotReady : GameProblemKind.Crashed;
    }

    private static string Describe(GameProblemKind kind, GameEvidence evidence)
    {
        var repair = evidence.IsStillRunning ? "Close Rec Room, then click Repair Game Files." : "Click Repair Game Files to fix it.";
        return kind switch
        {
            GameProblemKind.FilesMissing =>
                $"{evidence.Missing!.ShortDetail} Your antivirus may have removed {(evidence.Missing.Files.Count == 1 ? "it" : "them")}. {repair}",
            GameProblemKind.LoaderFailed =>
                $"The files that connect the game to LithiumRR could not start. {repair}",
            GameProblemKind.ConnectorMissing =>
                $"The game started without the file that connects it to LithiumRR. Your antivirus may have removed it. {repair}",
            GameProblemKind.ConnectorFailed =>
                $"The file that connects the game to LithiumRR did not load. {repair}",
            GameProblemKind.ServerUnreachable =>
                "The LithiumRR server cannot be reached right now. Check your internet connection, or wait until the status above says Online, then try again.",
            GameProblemKind.SteamVrMissing =>
                "SteamVR was not found on this PC. Rec Room needs it for every headset, also for a Meta Quest. Install SteamVR from Steam and connect your headset, or choose Screen mode.",
            GameProblemKind.VrNotReady when evidence.IsStillRunning =>
                "Rec Room did not find your headset, so it runs without VR. Close it, connect your headset, and open SteamVR. When SteamVR shows the headset, click Play again. You can also choose Screen mode.",
            GameProblemKind.VrNotReady =>
                "VR could not start. Connect your headset and open SteamVR. When SteamVR shows the headset, click Play again. You can also choose Screen mode.",
            GameProblemKind.WindowsComponentMissing =>
                "Windows is missing a Microsoft component that the game needs. Install the \"Visual C++ Redistributable\" (x64) from microsoft.com, restart your PC, and try again.",
            _ =>
                $"The game stopped after {DescribeSeconds(evidence.Uptime)} (code {DescribeCode(evidence.ExitCode)}). "
                + "Repair the game files first. If it still closes, export a support bundle and ask for help on Discord."
        };
    }

    private static string DescribeSeconds(TimeSpan uptime)
    {
        var seconds = Math.Max(1, (int)Math.Round(uptime.TotalSeconds));
        return seconds == 1 ? "1 second" : $"{seconds.ToString(CultureInfo.InvariantCulture)} seconds";
    }

    private static string DescribeCode(int? code) => code is null
        ? "unknown"
        : code is < 0 or > 0xFFFF
            ? "0x" + unchecked((uint)code.Value).ToString("X8", CultureInfo.InvariantCulture)
            : code.Value.ToString(CultureInfo.InvariantCulture);
}
