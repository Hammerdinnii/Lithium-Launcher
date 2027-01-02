namespace LithiumGameplay;

public sealed record LithiumFeature(string Id, FeatureAudience Audience, string? Capability);

// Who may see what is decided here and nowhere else. This only hides controls: the server checks every action again.
public sealed class LithiumFeatureRegistry
{
    public const string UiTheme = "misc.ui-theme";
    public const string LiveOverlay = "overlay.live-info";
    public const string SpeedrunTimer = "overlay.speedrun-timer";
    public const string SpeedrunRanks = "misc.speedrun-ranks";

    public const string ModPanel = "misc.mod-panel";
    public const string ModStatus = "mod.status";
    public const string FindPlayers = "mod.players.search";
    public const string WarnPlayer = "mod.players.warn";
    public const string TempBanPlayer = "mod.players.temp-ban";
    public const string UnlistRoom = "mod.rooms.unlist";
    public const string ClearScore = "mod.leaderboards.clear";

    public const string AdminPanel = "misc.admin-panel";
    public const string AdminStatus = "admin.status";
    public const string GrantTokens = "admin.tokens.grant";
    public const string GrantItem = "admin.items.grant";
    public const string ResetDailyCap = "admin.rewards.reset-daily-cap";
    public const string SetSpotlight = "admin.spotlight.set";
    public const string ClearOwnScores = "admin.leaderboards.clear-self";
    public const string CountHeldScores = "admin.leaderboards.quarantine";
    public const string BanPlayer = "admin.players.ban";
    public const string ToggleSignUps = "admin.signups.toggle";
    public const string DevDiagnostics = "overlay.dev-diagnostics";

    private readonly Dictionary<string, LithiumFeature> _features = new(StringComparer.Ordinal);

    public static LithiumFeatureRegistry Standard { get; } = CreateStandard();

    public IReadOnlyCollection<LithiumFeature> Features => _features.Values;

    public LithiumFeatureRegistry Register(string id, FeatureAudience audience = FeatureAudience.Admin, string? capability = null)
    {
        if (string.IsNullOrWhiteSpace(id) || !Enum.IsDefined(audience) || capability is not null && string.IsNullOrWhiteSpace(capability))
        {
            throw new ArgumentException("A feature needs a name, a known audience, and a capability that is not empty.");
        }

        return _features.TryAdd(id, new LithiumFeature(id, audience, capability))
            ? this
            : throw new ArgumentException($"The feature {id} is already registered.", nameof(id));
    }

    public bool IsFeatureVisible(string featureId, StaffSessionState staffState) =>
        _features.TryGetValue(featureId, out var feature)
        && MeetsAudience(staffState.Role, feature.Audience)
        && (feature.Capability is null || staffState.Capabilities.Contains(feature.Capability));

    private static bool MeetsAudience(StaffRole role, FeatureAudience audience) => audience switch
    {
        FeatureAudience.Public => true,
        FeatureAudience.Mod => role is StaffRole.Mod or StaffRole.Admin,
        _ => role is StaffRole.Admin
    };

    private static LithiumFeatureRegistry CreateStandard()
    {
        var registry = new LithiumFeatureRegistry();
        foreach (var id in new[] { UiTheme, LiveOverlay, SpeedrunTimer, SpeedrunRanks })
        {
            registry.Register(id, FeatureAudience.Public);
        }

        foreach (var id in new[] { ModPanel, ModStatus, FindPlayers, WarnPlayer, TempBanPlayer, UnlistRoom, ClearScore })
        {
            registry.Register(id, FeatureAudience.Mod);
        }

        foreach (var id in new[] { AdminPanel, AdminStatus, GrantTokens, GrantItem, ResetDailyCap, SetSpotlight, ClearOwnScores, BanPlayer, ToggleSignUps, DevDiagnostics })
        {
            registry.Register(id);
        }

        registry.Register(CountHeldScores, FeatureAudience.Admin, CountHeldScores);
        return registry;
    }
}
