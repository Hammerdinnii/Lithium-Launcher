using System.Text.Json;

namespace LithiumLauncher.Core.Configuration;

public sealed record ServerDefaults(string ServerUrl, PhotonSettings Photon)
{
    public static ServerDefaults Empty { get; } = new("", new PhotonSettings());

    public static ServerDefaults LoadEmbedded()
    {
        using var stream = typeof(ServerDefaults).Assembly.GetManifestResourceStream("server-defaults.json")
            ?? throw new LauncherException("The embedded server defaults are missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static ServerDefaults Parse(string json)
    {
        Document document;
        try
        {
            document = JsonSerializer.Deserialize<Document>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? new Document(null, null);
        }
        catch (JsonException exception)
        {
            throw new LauncherException("The server defaults are not valid JSON.", exception);
        }

        var url = document.ServerUrl?.Trim() ?? "";
        if (url.Length > 0 && ServerUrlPolicy.Evaluate(url) is { IsUsable: false } evaluation)
        {
            throw new LauncherException($"The default server address is not usable. {evaluation.Error}");
        }

        return new ServerDefaults(url, new PhotonSettings
        {
            RealtimeAppId = document.Photon?.RealtimeAppId?.Trim() ?? "",
            VoiceAppId = document.Photon?.VoiceAppId?.Trim() ?? "",
            ChatAppId = document.Photon?.ChatAppId?.Trim() ?? ""
        });
    }

    private sealed record Document(string? ServerUrl, PhotonDocument? Photon);

    private sealed record PhotonDocument(string? RealtimeAppId, string? VoiceAppId, string? ChatAppId);
}
