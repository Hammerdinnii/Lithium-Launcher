using System.Security;
using Microsoft.Win32;

namespace LithiumLauncher.Core.Platform;

public interface IRegistryReader
{
    bool IsAvailable { get; }

    string? Read(string key, string name);
}

public sealed class SystemRegistryReader : IRegistryReader
{
    public bool IsAvailable => OperatingSystem.IsWindows();

    public string? Read(string key, string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return Registry.GetValue(key, name, null) as string;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }
}
