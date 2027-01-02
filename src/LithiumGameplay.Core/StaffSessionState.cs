namespace LithiumGameplay;

public sealed record StaffIdentity(StaffRole Role, int? AccountId, string? Username, IReadOnlySet<string> Capabilities);

// Starts as a player and falls back to a player. Only an answer of the server can change that.
public sealed class StaffSessionState
{
    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    public StaffRole Role { get; private set; } = StaffRole.Player;

    public IReadOnlySet<string> Capabilities { get; private set; } = Nothing;

    public bool IsModPanelExpanded { get; private set; }

    public bool IsAdminPanelExpanded { get; private set; }

    public int AccessVersion { get; private set; }

    public bool Accept(StaffIdentity identity)
    {
        if (identity.Role == StaffRole.Player)
        {
            return Reset();
        }

        if (identity.Role == Role && identity.Capabilities.SetEquals(Capabilities))
        {
            return false;
        }

        (Role, Capabilities) = (identity.Role, identity.Capabilities);
        IsAdminPanelExpanded &= Role == StaffRole.Admin;
        AccessVersion++;
        return true;
    }

    public bool Reset()
    {
        if (Role == StaffRole.Player)
        {
            return false;
        }

        (Role, Capabilities, IsModPanelExpanded, IsAdminPanelExpanded) = (StaffRole.Player, Nothing, false, false);
        AccessVersion++;
        return true;
    }

    public void ToggleModPanel() => IsModPanelExpanded = Role != StaffRole.Player && !IsModPanelExpanded;

    public void ToggleAdminPanel() => IsAdminPanelExpanded = Role == StaffRole.Admin && !IsAdminPanelExpanded;
}
