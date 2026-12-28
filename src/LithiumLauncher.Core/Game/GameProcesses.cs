using System.Diagnostics;

namespace LithiumLauncher.Core.Game;

public static class GameProcesses
{
    public static void RequireClosed(GameInstall install)
    {
        if (install.ExecutablePath is null)
        {
            return;
        }

        var running = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(install.ExecutablePath));
        foreach (var process in running)
        {
            process.Dispose();
        }

        if (running.Length > 0)
        {
            throw new LauncherException("Close Rec Room first, then try again.");
        }
    }
}
