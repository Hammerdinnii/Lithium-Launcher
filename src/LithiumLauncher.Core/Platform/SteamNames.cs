namespace LithiumLauncher.Core.Platform;

public static class SteamNames
{
    private const string Key = @"HKEY_CURRENT_USER\Software\Valve\Steam";

    public static IReadOnlyList<string> Find(IRegistryReader registry) =>
    [
        .. new[] { registry.Read(Key, "AutoLoginUser"), registry.Read(Key, "LastGameNameUsed") }
            .OfType<string>()
            .Select(name => name.Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
    ];
}
