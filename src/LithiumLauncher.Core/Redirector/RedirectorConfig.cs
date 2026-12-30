using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Core.Redirector;

public static class RedirectorConfig
{
    private const string ServerSection = "Server";
    private const string PhotonSection = "Photon";
    private const string AdvancedSection = "Advanced";

    public static IReadOnlyList<BepInExSetting> GetRequiredSettings(LauncherConfig config)
    {
        var evaluation = ServerUrlPolicy.Evaluate(config.ServerUrl);
        if (!evaluation.IsUsable)
        {
            throw new LauncherException(evaluation.Error ?? SetupInspector.ServerMissing);
        }

        return
        [
            new BepInExSetting(ServerSection, "RecNet NameServer Host", ServerUrlPolicy.ToOrigin(evaluation.Address!)),
            new BepInExSetting(PhotonSection, "App Id Realtime", PhotonId(config.Photon.RealtimeAppId, "Realtime")),
            new BepInExSetting(PhotonSection, "App Id Voice", PhotonId(config.Photon.VoiceAppId, "Voice")),
            new BepInExSetting(PhotonSection, "App Id Chat", PhotonId(config.Photon.ChatAppId, "Chat")),
            new BepInExSetting(AdvancedSection, "Debug", "false"),
            new BepInExSetting(AdvancedSection, "Suppress DUID Mismatch", "true"),
            new BepInExSetting(AdvancedSection, "Simulate DUID Mismatch", "false"),
            new BepInExSetting(AdvancedSection, "Corrupt Stored DUID", "false")
        ];
    }

    public static async Task WriteAsync(string path, LauncherConfig config, CancellationToken cancellationToken = default)
    {
        await BepInExConfigFile.UpdateAsync(path, GetRequiredSettings(config), cancellationToken).ConfigureAwait(false);
    }

    public static bool IsCurrent(string path, LauncherConfig config)
    {
        if (!ServerUrlPolicy.Evaluate(config.ServerUrl).IsUsable)
        {
            return false;
        }

        try
        {
            return BepInExConfigFile.Contains(path, GetRequiredSettings(config));
        }
        catch (LauncherException)
        {
            return false;
        }
    }

    private static string PhotonId(string value, string name)
    {
        if (value.Length == 0)
        {
            return "";
        }

        return Guid.TryParse(value, out var id)
            ? id.ToString("D")
            : throw new LauncherException($"The Photon {name} App ID is not valid. It looks like 00000000-0000-0000-0000-000000000000.");
    }
}
