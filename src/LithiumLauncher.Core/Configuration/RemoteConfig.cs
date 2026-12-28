using System.Text.Json;

namespace LithiumLauncher.Core.Configuration;

public sealed record RemoteConfig(bool ReadyForPlay, PhotonSettings Photon)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static RemoteConfig Parse(ReadOnlyMemory<byte> utf8Json)
    {
        var document = JsonSerializer.Deserialize<Document>(utf8Json.Span, Options);
        if (document?.ReadyForPlay is not { } ready)
        {
            throw new JsonException("The launcher config does not say whether the server is ready.");
        }

        if (!ready)
        {
            return new RemoteConfig(false, new PhotonSettings());
        }

        var photon = new PhotonSettings
        {
            RealtimeAppId = document.Photon?.RealtimeAppId?.Trim() ?? "",
            VoiceAppId = document.Photon?.VoiceAppId?.Trim() ?? "",
            ChatAppId = document.Photon?.ChatAppId?.Trim() ?? ""
        };
        return photon.IsComplete
            ? new RemoteConfig(true, photon)
            : throw new JsonException("The launcher config says the server is ready, but its Photon App IDs are not usable.");
    }

    public byte[] ToUtf8Json() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    private sealed record Document(bool? ReadyForPlay, PhotonDocument? Photon);

    private sealed record PhotonDocument(string? RealtimeAppId, string? VoiceAppId, string? ChatAppId);
}
