namespace LithiumLauncher.Core;

public sealed record AppPaths(string Root)
{
    public string ConfigFile => Path.Combine(Root, "launcher-config.json");

    public string RemoteConfigCache => Path.Combine(Root, "server-config.json");

    public string DismissedNotices => Path.Combine(Root, "dismissed-notices.json");

    public string LogsDirectory => Path.Combine(Root, "logs");

    public string ComponentCache => Path.Combine(Root, "components");

    public string RemovedPlugins => Path.Combine(Root, "removed-plugins");

    public string ToolSessions => Path.Combine(Root, "tool-sessions");

    public string TokenJournal => Path.Combine(Root, "steam-session.pending.json");

    public string Updates => Path.Combine(Root, "Updates");

    public string DefaultInstallDirectory => Path.Combine(Root, "Game");

    public static AppPaths ForCurrentUser()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        return new AppPaths(Path.Combine(local, "LithiumRR"));
    }
}
