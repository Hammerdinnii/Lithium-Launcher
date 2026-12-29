using System.Text.RegularExpressions;

namespace LithiumLauncher.Core.Launch;

public sealed partial class GameLogScanner
{
    private const string Connector = "[RecNet Plugin ";

    private bool _connectorSeen;

    public GameProblemKind? Finding { get; private set; }

    public int ConnectionErrors { get; private set; }

    public bool MentionsVrTrouble { get; private set; }

    public void Read(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            Read(line);
        }
    }

    public void Read(string line)
    {
        if (Header().Match(line) is not { Success: true } header)
        {
            return;
        }

        var level = header.Groups["level"].Value;
        var source = header.Groups["source"].Value;
        var message = line[header.Length..];
        Finding ??= source switch
        {
            "BepInEx" or "Preloader" or "InteropManager" => FindLoaderProblem(level, message),
            _ => null
        };

        if (level is "Fatal" or "Error" or "Warning")
        {
            ConnectionErrors += ConnectionTrouble().IsMatch(message) ? 1 : 0;
            MentionsVrTrouble |= VrTrouble().IsMatch(message);
        }
    }

    public void ReadUnity(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            ConnectionErrors += UnityConnectionTrouble().IsMatch(line) ? 1 : 0;
            MentionsVrTrouble |= UnityVrTrouble().IsMatch(line);
        }
    }

    private GameProblemKind? FindLoaderProblem(string level, string message)
    {
        if (message.Contains(Connector, StringComparison.Ordinal))
        {
            _connectorSeen |= message.StartsWith("Loading ", StringComparison.Ordinal);
            return ConnectorRefused().IsMatch(message) ? GameProblemKind.ConnectorFailed : null;
        }

        if (level == "Fatal"
            || message.StartsWith("Unable to execute IL2CPP chainloader", StringComparison.Ordinal)
            || message.StartsWith("Failed to generate Il2Cpp interop assemblies", StringComparison.Ordinal)
            || message.StartsWith("Error occurred loading plugins", StringComparison.Ordinal))
        {
            return GameProblemKind.LoaderFailed;
        }

        return !_connectorSeen && message.StartsWith("Chainloader startup complete", StringComparison.Ordinal)
            ? GameProblemKind.ConnectorMissing
            : null;
    }

    [GeneratedRegex(@"^\[(?<level>[A-Za-z]+)\s*:\s*(?<source>[^\]]+)\] ", RegexOptions.CultureInvariant)]
    private static partial Regex Header();

    [GeneratedRegex(@"^(?:Error loading|Could not load|Skipping) \[RecNet Plugin ", RegexOptions.CultureInvariant)]
    private static partial Regex ConnectorRefused();

    [GeneratedRegex(
        @"NO RESPONSE \(state=|No such host is known|No connection could be made|actively refused|NameResolutionFailure|ConnectionTimedOut|SocketException|Cannot resolve destination host|Cannot connect to destination host|ExceptionOnConnect|DnsExceptionOnConnect",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ConnectionTrouble();

    [GeneratedRegex(
        @"VRInitError|HmdNotFound|XR_ERROR_(?:RUNTIME_UNAVAILABLE|RUNTIME_FAILURE|FORM_FACTOR_UNAVAILABLE|INITIALIZATION_FAILED)|(?:failed|unable) to (?:initiali[sz]e|load|start) (?:OpenVR|OpenXR|Oculus|SteamVR)|no (?:active )?(?:OpenXR|VR) runtime",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex VrTrouble();

    [GeneratedRegex(@"Failed to connect to RecNet|System\.Net\.Sockets\.SocketException", RegexOptions.CultureInvariant)]
    private static partial Regex UnityConnectionTrouble();

    [GeneratedRegex(@"VRInitError_(?!None\b)|Could not initialize OpenVR|Unable to start VR Subsystem", RegexOptions.CultureInvariant)]
    private static partial Regex UnityVrTrouble();
}
