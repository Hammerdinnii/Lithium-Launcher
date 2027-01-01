using System.Globalization;

namespace LithiumLauncher.Core.Updates;

public enum UpdateFailure
{
    StillRunning,
    NotReplaced,
    DidNotStart
}

public sealed record UpdateArguments
{
    private const string ApplyFlag = "--apply-update";
    private const string ProcessFlag = "--pid";
    private const string TargetFlag = "--target";
    private const string CleanupFlag = "--cleanup-update";
    private const string FailedFlag = "--update-failed";

    public bool IsSwap { get; init; }

    public int? ProcessId { get; init; }

    public string? Target { get; init; }

    public string? StagedPath { get; init; }

    public UpdateFailure? Failure { get; init; }

    public static UpdateArguments Parse(IReadOnlyList<string> arguments) => new()
    {
        IsSwap = arguments.Contains(ApplyFlag, StringComparer.Ordinal),
        ProcessId = int.TryParse(Read(arguments, ProcessFlag), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null,
        Target = Read(arguments, TargetFlag),
        StagedPath = Read(arguments, CleanupFlag),
        Failure = Enum.GetValues<UpdateFailure>()
            .Where(failure => failure.ToString() == Read(arguments, FailedFlag))
            .Select(failure => (UpdateFailure?)failure)
            .FirstOrDefault()
    };

    public static string[] ForSwap(int processId, string target) =>
        [ApplyFlag, ProcessFlag, processId.ToString(CultureInfo.InvariantCulture), TargetFlag, target];

    public static string[] ForCleanup(string stagedPath) => [CleanupFlag, stagedPath];

    public static string[] ForFailure(UpdateFailure failure, string stagedPath) => [FailedFlag, failure.ToString(), CleanupFlag, stagedPath];

    private static string? Read(IReadOnlyList<string> arguments, string flag)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == flag)
            {
                return arguments[index + 1];
            }
        }

        return null;
    }
}
