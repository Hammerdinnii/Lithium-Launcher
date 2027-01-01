using System.Text.Json;
using LithiumLauncher.Core.Plugins;

namespace LithiumLauncher.Core.Configuration;

public sealed record RemoteConfig(bool ReadyForPlay, PhotonSettings Photon)
{
    private const int MaxAnnouncementLength = 500;
    private const int MaxAddressLength = 500;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public string? Announcement { get; init; }

    public string? LatestLauncherVersion { get; init; }

    public string? MinLauncherVersion { get; init; }

    public string? LauncherDownloadUrl { get; init; }

    public string? LauncherSha256 { get; init; }

    public ServerPluginList Plugins { get; init; } = ServerPluginList.Empty;

    public static RemoteConfig Parse(ReadOnlyMemory<byte> utf8Json, Uri? server = null)
    {
        var document = JsonSerializer.Deserialize<Document>(utf8Json.Span, Options);
        if (document?.ReadyForPlay is not { } ready)
        {
            throw new JsonException("The launcher config does not say whether the server is ready.");
        }

        return new RemoteConfig(ready, ready ? ReadPhoton(document) : new PhotonSettings())
        {
            Announcement = PlainText.Clean(ReadText(document.Announcement), MaxAnnouncementLength),
            LatestLauncherVersion = LauncherVersion.TryParse(ReadText(document.LatestLauncherVersion))?.ToString(),
            MinLauncherVersion = LauncherVersion.TryParse(ReadText(document.MinLauncherVersion))?.ToString(),
            LauncherDownloadUrl = PlainText.Clean(ReadText(document.LauncherDownloadUrl), MaxAddressLength),
            LauncherSha256 = PlainText.Clean(ReadText(document.LauncherSha256), MaxAddressLength),
            Plugins = ServerPluginList.Parse(document.Plugins, server)
        };
    }

    public byte[] ToUtf8Json() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    private static PhotonSettings ReadPhoton(Document document)
    {
        var photon = new PhotonSettings
        {
            RealtimeAppId = document.Photon?.RealtimeAppId?.Trim() ?? "",
            VoiceAppId = document.Photon?.VoiceAppId?.Trim() ?? "",
            ChatAppId = document.Photon?.ChatAppId?.Trim() ?? ""
        };
        return photon.IsComplete
            ? photon
            : throw new JsonException("The launcher config says the server is ready, but its Photon App IDs are not usable.");
    }

    private static string? ReadText(JsonElement? value) => value is { } element ? PlainText.Read(element) : null;

    private sealed record Document(
        bool? ReadyForPlay,
        PhotonDocument? Photon,
        JsonElement? Announcement,
        JsonElement? LatestLauncherVersion,
        JsonElement? MinLauncherVersion,
        JsonElement? LauncherDownloadUrl,
        JsonElement? LauncherSha256,
        JsonElement? Plugins);

    private sealed record PhotonDocument(string? RealtimeAppId, string? VoiceAppId, string? ChatAppId);
}
