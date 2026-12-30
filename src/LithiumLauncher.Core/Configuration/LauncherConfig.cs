using System.Text.Json.Serialization;

namespace LithiumLauncher.Core.Configuration;

[JsonConverter(typeof(JsonStringEnumConverter<LaunchMode>))]
public enum LaunchMode
{
    VR,
    Screen
}

public sealed record PhotonSettings
{
    public string RealtimeAppId { get; init; } = "";

    public string VoiceAppId { get; init; } = "";

    public string ChatAppId { get; init; } = "";

    [JsonIgnore]
    public bool IsComplete => IsAppId(RealtimeAppId) && IsAppId(VoiceAppId) && (ChatAppId.Length == 0 || IsAppId(ChatAppId));

    public IEnumerable<string> Values()
    {
        yield return RealtimeAppId;
        yield return VoiceAppId;
        yield return ChatAppId;
    }

    private static bool IsAppId(string value) => Guid.TryParse(value, out var id) && id != Guid.Empty;
}

public sealed record LauncherConfig
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public string InstallDirectory { get; init; } = "";

    public string ServerUrl { get; init; } = "";

    public PhotonSettings Photon { get; init; } = new();

    public LaunchMode LaunchMode { get; init; } = LaunchMode.Screen;

    public string CustomLaunchFlags { get; init; } = "";

    public bool OptionalPlugins { get; init; } = true;
}
