using System.ComponentModel;

namespace LithiumLauncher.Core;

public static class FileProblem
{
    public const string DiskFull = "Your disk is full. Free up some space, or choose a folder on another drive in Settings, then try again.";
    public const string InUse = "A file is open in another program. Close Rec Room and try again.";
    public const string NoAccess = "Windows did not let the launcher change a file. Choose another install folder in Settings, or check that your antivirus is not protecting this one.";
    public const string DriveGone = "The drive with your install folder is not available. Connect it again, or choose another folder in Settings.";
    public const string Antivirus = "Your antivirus blocked or removed a file while it was being set up. Open Windows Security, then Protection history, allow the file, and try again.";
    public const string Blocked = "Windows or your antivirus blocked a program the launcher needs. Open Windows Security, then Protection history, allow it, and try again.";
    public const string Unknown = "A file could not be read or written. Close Rec Room, check your free disk space, and try again.";

    private const int Win32Facility = unchecked((int)0x80070000);

    public static string Describe(Exception exception) => exception switch
    {
        FileNotFoundException => Antivirus,
        UnauthorizedAccessException => NoAccess,
        _ => WindowsErrorOf(exception) switch
        {
            5 => NoAccess,
            32 or 33 => InUse,
            39 or 112 => DiskFull,
            3 or 15 or 21 or 55 or 1167 => DriveGone,
            225 or 226 => Antivirus,
            _ => Unknown
        }
    };

    public static bool IsDiskFull(Exception exception) => WindowsErrorOf(exception) is 39 or 112;

    public static bool IsAntivirusBlock(Exception exception) => WindowsErrorOf(exception) is 225 or 226;

    public static bool IsBlockedStart(int windowsError) => windowsError is 5 or 225 or 226 or 1260 or 4551;

    private static int WindowsErrorOf(Exception exception) => exception switch
    {
        Win32Exception native => native.NativeErrorCode,
        _ when (exception.HResult & unchecked((int)0xFFFF0000)) == Win32Facility => exception.HResult & 0xFFFF,
        _ => 0
    };
}
