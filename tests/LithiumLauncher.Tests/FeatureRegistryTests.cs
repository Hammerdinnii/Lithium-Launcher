using LithiumGameplay;
using static LithiumGameplay.LithiumFeatureRegistry;

namespace LithiumLauncher.Tests;

public sealed class FeatureRegistryTests
{
    [Theory]
    [InlineData(StaffRole.Player, true, false, false)]
    [InlineData(StaffRole.Mod, true, true, false)]
    [InlineData(StaffRole.Admin, true, true, true)]
    public void EachRoleSeesItsOwnAudienceAndTheOnesBelow(StaffRole role, bool seesPublic, bool seesMod, bool seesAdmin)
    {
        var registry = new LithiumFeatureRegistry().Register("public", FeatureAudience.Public).Register("mod", FeatureAudience.Mod).Register("admin", FeatureAudience.Admin);
        var state = StateOf(role);

        Assert.Equal(seesPublic, registry.IsFeatureVisible("public", state));
        Assert.Equal(seesMod, registry.IsFeatureVisible("mod", state));
        Assert.Equal(seesAdmin, registry.IsFeatureVisible("admin", state));
    }

    [Theory]
    [InlineData(StaffRole.Player, false)]
    [InlineData(StaffRole.Mod, false)]
    [InlineData(StaffRole.Admin, true)]
    public void AnAdminToolNeedsTheRoleAndTheCapability(StaffRole role, bool isVisible)
    {
        var registry = new LithiumFeatureRegistry().Register("tool", FeatureAudience.Admin, "items.grant");

        Assert.Equal(isVisible, registry.IsFeatureVisible("tool", StateOf(role, "items.grant")));
        Assert.False(registry.IsFeatureVisible("tool", StateOf(role)));
        Assert.False(registry.IsFeatureVisible("tool", StateOf(role, "items.grant.all", "ITEMS.GRANT")));
    }

    [Theory]
    [InlineData(StaffRole.Player, false)]
    [InlineData(StaffRole.Mod, true)]
    [InlineData(StaffRole.Admin, true)]
    public void AModeratorToolCanNeedACapabilityToo(StaffRole role, bool isVisible)
    {
        var registry = new LithiumFeatureRegistry().Register("tool", FeatureAudience.Mod, "warn");

        Assert.Equal(isVisible, registry.IsFeatureVisible("tool", StateOf(role, "warn")));
        Assert.False(registry.IsFeatureVisible("tool", StateOf(role)));
    }

    [Fact]
    public void AFeatureWithoutAnAudienceIsForAdmins()
    {
        var registry = new LithiumFeatureRegistry().Register("new");

        Assert.Equal(FeatureAudience.Admin, Assert.Single(registry.Features).Audience);
        Assert.False(registry.IsFeatureVisible("new", StateOf(StaffRole.Mod)));
    }

    [Fact]
    public void AFeatureNobodyRegisteredIsInvisibleForAdminsToo() => Assert.False(Standard.IsFeatureVisible("misc.unknown", StateOf(StaffRole.Admin)));

    [Fact]
    public void MistakesInTheRegistryAreNotAccepted()
    {
        var registry = new LithiumFeatureRegistry().Register("tool");

        Assert.Throws<ArgumentException>(() => registry.Register("tool", FeatureAudience.Public));
        Assert.Throws<ArgumentException>(() => registry.Register(" "));
        Assert.Throws<ArgumentException>(() => registry.Register("other", (FeatureAudience)7));
        Assert.Throws<ArgumentException>(() => registry.Register("other", FeatureAudience.Mod, ""));
        Assert.Equal(FeatureAudience.Admin, Assert.Single(registry.Features).Audience);
    }

    [Fact]
    public void PlayersSeeOnlyThePublicFeatures()
    {
        var player = new StaffSessionState();

        Assert.Equal(new[] { LithiumFeatureRegistry.SpeedrunRanks, UiTheme, LiveOverlay, LithiumFeatureRegistry.SpeedrunTimer }, Standard.Features.Select(feature => feature.Id).Where(id => Standard.IsFeatureVisible(id, player)).Order());
    }

    [Fact]
    public void ModeratorsNeverSeeTheEconomyOrServerTools()
    {
        var mod = StateOf(StaffRole.Mod);

        Assert.All(new[] { AdminPanel, AdminStatus, GrantTokens, GrantItem, ResetDailyCap, SetSpotlight, ClearOwnScores, BanPlayer, ToggleSignUps, DevDiagnostics, CountHeldScores }, id => Assert.False(Standard.IsFeatureVisible(id, mod)));
        Assert.All(new[] { ModPanel, ModStatus, FindPlayers, WarnPlayer, TempBanPlayer, UnlistRoom, ClearScore }, id => Assert.True(Standard.IsFeatureVisible(id, mod)));
        Assert.All(Standard.Features, feature => Assert.True(Standard.IsFeatureVisible(feature.Id, StateOf(StaffRole.Admin, CountHeldScores))));
    }

    [Fact]
    public void TheQuarantineCountNeedsAnAdminAndAServerThatHasIt()
    {
        Assert.False(Standard.IsFeatureVisible(CountHeldScores, StateOf(StaffRole.Player, CountHeldScores)));
        Assert.False(Standard.IsFeatureVisible(CountHeldScores, StateOf(StaffRole.Mod, CountHeldScores)));
        Assert.False(Standard.IsFeatureVisible(CountHeldScores, StateOf(StaffRole.Admin)));
        Assert.True(Standard.IsFeatureVisible(CountHeldScores, StateOf(StaffRole.Admin, CountHeldScores)));
    }

    private static StaffSessionState StateOf(StaffRole role, params string[] capabilities)
    {
        var state = new StaffSessionState();
        state.Accept(new StaffIdentity(role, 1, null, capabilities.ToHashSet()));
        return state;
    }
}
