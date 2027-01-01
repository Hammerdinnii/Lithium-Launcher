using System.Diagnostics;

namespace LithiumLauncher.Core.Game;

public static class GameProcesses
{
    private const string GameName = "RecRoom";

    public static void RequireClosed(GameInstall install)
    {
        if (install.ExecutablePath is not null && IsRunning(Path.GetFileNameWithoutExtension(install.ExecutablePath)))
        {
            throw new LauncherException("Close Rec Room first, then try again.");
        }
    }

    public static bool IsGameRunning() => IsRunning(GameName);

    private static bool IsRunning(string name)
    {
        var running = Process.GetProcessesByName(name);
        foreach (var process in running)
        {
            process.Dispose();
        }

        return running.Length > 0;
    }
}
