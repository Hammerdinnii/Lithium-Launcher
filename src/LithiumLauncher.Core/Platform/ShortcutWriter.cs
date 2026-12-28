using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace LithiumLauncher.Core.Platform;

public interface IShortcutWriter
{
    void Write(string shortcutPath, string targetPath, string description);
}

public sealed class SystemShortcutWriter : IShortcutWriter
{
    public void Write(string shortcutPath, string targetPath, string description)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new LauncherException("Shortcuts can only be created on Windows.");
        }

        try
        {
            Save(shortcutPath, targetPath, description);
        }
        catch (COMException exception)
        {
            throw new LauncherException("Windows did not let the launcher create the shortcut.", exception);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void Save(string shortcutPath, string targetPath, string description)
    {
        var link = (IShellLink)(object)new ShellLink();
        try
        {
            link.SetPath(targetPath);
            link.SetWorkingDirectory(Path.GetDirectoryName(targetPath)!);
            link.SetDescription(description);
            link.SetIconLocation(targetPath, 0);
            ((IPersistFile)link).Save(shortcutPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private sealed class ShellLink;

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLink
    {
        void GetPath(IntPtr file, int capacity, IntPtr data, uint flags);

        void GetIDList(out IntPtr list);

        void SetIDList(IntPtr list);

        void GetDescription(IntPtr name, int capacity);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetWorkingDirectory(IntPtr directory, int capacity);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

        void GetArguments(IntPtr arguments, int capacity);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

        void GetHotkey(out short hotkey);

        void SetHotkey(short hotkey);

        void GetShowCmd(out int command);

        void SetShowCmd(int command);

        void GetIconLocation(IntPtr path, int capacity, out int index);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);

        void Resolve(IntPtr window, uint flags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
