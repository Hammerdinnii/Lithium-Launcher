namespace LithiumLauncher.Core.Launch;

public static class UnityLog
{
    private const int MaxInfoBytes = 4096;

    public static string DefaultRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow");

    public static string? FindPath(string executablePath, string root)
    {
        try
        {
            var info = new FileInfo(Path.Combine(
                Path.GetDirectoryName(executablePath)!,
                Path.GetFileNameWithoutExtension(executablePath) + "_Data",
                "app.info"));
            if (!info.Exists || info.Length > MaxInfoBytes)
            {
                return null;
            }

            var names = File.ReadAllLines(info.FullName).Select(name => name.Trim()).Take(2).ToArray();
            return names.Length == 2 && names.All(IsFolderName) ? Path.Combine(root, names[0], names[1], "Player.log") : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsFolderName(string name) =>
        name.Length > 0 && name.Trim('.').Length > 0 && name.IndexOfAny(['/', '\\', ':', '\0']) < 0;
}
