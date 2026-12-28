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
    public bool IsComplete =>
        Guid.TryParse(RealtimeAppId, out _) && Guid.TryParse(VoiceAppId, out _) && Guid.TryParse(ChatAppId, out _);

    public IEnumerable<string> Values()
    {
        yield return RealtimeAppId;
        yield return VoiceAppId;
        yield return ChatAppId;
    }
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
}
