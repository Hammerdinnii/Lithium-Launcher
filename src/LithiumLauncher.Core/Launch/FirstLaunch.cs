namespace LithiumLauncher.Core.Launch;

public static class FirstLaunch
{
    public static string GetMarkerPath(string installDirectory) =>
        Path.Combine(installDirectory, "BepInEx", "interop", "assembly-hash.txt");

    public static bool IsPending(string installDirectory) => !File.Exists(GetMarkerPath(installDirectory));
}
