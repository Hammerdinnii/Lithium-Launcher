using System.Text.RegularExpressions;

namespace LithiumLauncher.Core.Steam;

public enum SteamProblemKind
{
    ToolStopped,
    SignInFailed,
    ConnectionLost,
    WrongPassword,
    WrongGuardCode,
    SignInExpired,
    NotApproved,
    RateLimited,
    AccountRestricted,
    NotOwned,
    BuildUnavailable,
    NoConnection,
    SteamUnavailable,
    MissingDotNet,
    MissingVisualCpp,
    DiskFull,
    FolderAccess,
    FileInUse,
    ToolBlocked,
    Cancelled
}

public sealed partial record SteamProblem(SteamProblemKind Kind, string Message)
{
    private static readonly (string Text, SteamProblemKind Kind)[] KnownLines =
    [
        ("is not available from this account", SteamProblemKind.NotOwned),
        ("No valid depot key for", SteamProblemKind.NotOwned),
        ("No manifest request code was returned", SteamProblemKind.BuildUnavailable),
        ("Unable to download manifest", SteamProblemKind.BuildUnavailable),
        ("Couldn't find any depots to download", SteamProblemKind.BuildUnavailable),
        ("not listed for app", SteamProblemKind.BuildUnavailable),
        ("Could not connect to Steam", SteamProblemKind.NoConnection),
        ("Failed to retrieve any download servers", SteamProblemKind.NoConnection),
        ("No such host is known", SteamProblemKind.NoConnection),
        ("Unable to get license list", SteamProblemKind.SteamUnavailable),
        ("not enough space", SteamProblemKind.DiskFull),
        ("No space left on device", SteamProblemKind.DiskFull),
        ("being used by another process", SteamProblemKind.FileInUse),
        ("Unable to create install directories", SteamProblemKind.FolderAccess),
        ("Failed to allocate file", SteamProblemKind.FolderAccess),
        ("Failed to resize file", SteamProblemKind.FolderAccess),
        ("Access to the path", SteamProblemKind.FolderAccess),
        ("contains a virus", SteamProblemKind.ToolBlocked),
        ("You must install .NET", SteamProblemKind.MissingDotNet),
        ("You must install or update .NET", SteamProblemKind.MissingDotNet),
        ("Failed to find any server with chunk", SteamProblemKind.ConnectionLost),
        ("Lost connection to Steam", SteamProblemKind.ConnectionLost),
        ("Connection to Steam failed", SteamProblemKind.ConnectionLost),
        ("Connection timeout downloading", SteamProblemKind.ConnectionLost),
        ("Encountered error downloading", SteamProblemKind.ConnectionLost),
        ("Encountered unexpected error downloading", SteamProblemKind.ConnectionLost),
        ("The SSL connection could not be established", SteamProblemKind.NoConnection),
        ("actively refused", SteamProblemKind.NoConnection),
        ("did not properly respond after a period of time", SteamProblemKind.NoConnection),
        ("forcibly closed by the remote host", SteamProblemKind.ConnectionLost),
        ("Failed to authenticate with Steam", SteamProblemKind.SignInFailed),
        ("Unable to login to Steam3", SteamProblemKind.SignInFailed),
        ("Unable to get steam3 credentials", SteamProblemKind.SignInFailed),
        ("InitializeSteam failed", SteamProblemKind.SignInFailed)
    ];

    public bool StopsAFinishedDownload => Kind is SteamProblemKind.NotOwned or SteamProblemKind.BuildUnavailable;

    public static SteamProblem For(SteamProblemKind kind) => new(kind, Describe(kind));

    public static SteamProblem? FromLine(string line)
    {
        if (SignInResult().Match(line) is { Success: true } match && FromSteamResult(match.Groups["result"].Value) is { } result)
        {
            return For(result);
        }

        if (MissingLibrary().Match(line) is { Success: true } missing)
        {
            return For(missing.Groups["host"].Success ? SteamProblemKind.MissingDotNet : SteamProblemKind.MissingVisualCpp);
        }

        foreach (var (text, kind) in KnownLines)
        {
            if (line.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return For(kind);
            }
        }

        return null;
    }

    public static SteamProblem FromExitCode(int exitCode) => unchecked((uint)exitCode) switch
    {
        0x80008081 or 0x80008082 or 0x80008083 or 0x80008096 => For(SteamProblemKind.MissingDotNet),
        0xC0000135 or 0xC0000139 or 0xC000007B or 0xC0000142 => For(SteamProblemKind.MissingVisualCpp),
        _ => new SteamProblem(
            SteamProblemKind.ToolStopped,
            $"The Steam download tool stopped before it was done (code {exitCode}). Try again. If it keeps happening, export a support bundle in Settings and ask for help on Discord.")
    };

    public static SteamProblem FromStartError(int windowsError) => windowsError switch
    {
        _ when FileProblem.IsBlockedStart(windowsError) => For(SteamProblemKind.ToolBlocked),
        126 or 127 => For(SteamProblemKind.MissingVisualCpp),
        _ => new SteamProblem(
            SteamProblemKind.ToolBlocked,
            "The Steam download tool could not be started. Your antivirus may have removed it. Try again, or open Windows Security, then Protection history, to allow it.")
    };

    public bool Outranks(SteamProblem? other) => other is null || Rank(Kind) > Rank(other.Kind);

    private static int Rank(SteamProblemKind kind) => kind switch
    {
        SteamProblemKind.ToolStopped => 0,
        SteamProblemKind.SignInFailed => 1,
        SteamProblemKind.ConnectionLost => 2,
        _ => 3
    };

    private static SteamProblemKind? FromSteamResult(string result) => result switch
    {
        "InvalidPassword" or "InvalidName" or "IllegalPassword" or "PasswordUnset" or "AccountNotFound" => SteamProblemKind.WrongPassword,
        "TwoFactorCodeMismatch" or "TwoFactorActivationCodeMismatch" or "InvalidLoginAuthCode" => SteamProblemKind.WrongGuardCode,
        "ExpiredLoginAuthCode" or "Expired" or "FileNotFound" => SteamProblemKind.SignInExpired,
        "AccessDenied" or "Cancelled" or "Revoked" => SteamProblemKind.NotApproved,
        "RateLimitExceeded" or "AccountLoginDeniedThrottle" or "LimitExceeded" => SteamProblemKind.RateLimited,
        "AccountDisabled" or "AccountLockedDown" or "AccountLogonDeniedVerifiedEmailRequired" or "Banned" or "Suspended" => SteamProblemKind.AccountRestricted,
        "ServiceUnavailable" or "ServiceReadOnly" or "Busy" or "Timeout" or "NoConnection" or "RemoteCallFailed" or "TryAnotherCM" => SteamProblemKind.SteamUnavailable,
        "ConnectFailed" or "HostUnreachable" or "NetworkFailure" => SteamProblemKind.NoConnection,
        _ => null
    };

    private static string Describe(SteamProblemKind kind) => kind switch
    {
        SteamProblemKind.SignInFailed =>
            "Steam sign-in did not succeed. Wait a moment and try again.",
        SteamProblemKind.ConnectionLost =>
            "The connection to Steam was lost. Check your internet connection and try again. Files that already arrived are kept.",
        SteamProblemKind.WrongPassword =>
            "Steam did not accept that account name or password. Check both and try again. Use the name you sign in to Steam with, not your email address or profile name.",
        SteamProblemKind.WrongGuardCode =>
            "Steam did not accept that Steam Guard code. Codes change quickly, so try again with the newest one.",
        SteamProblemKind.SignInExpired =>
            "The Steam sign-in took too long and expired. Try again and enter the newest code, or approve it on your phone, right away.",
        SteamProblemKind.NotApproved =>
            "Steam says the sign-in was refused. Try again, and approve it in the Steam Mobile App when it asks.",
        SteamProblemKind.AccountRestricted =>
            "Steam does not let this account sign in right now. Sign in at store.steampowered.com to see what Steam needs from you, then try again.",
        SteamProblemKind.RateLimited =>
            "Steam has paused sign-ins because there were too many attempts. Wait about 30 minutes, then try again.",
        SteamProblemKind.NotOwned =>
            "This Steam account does not have Rec Room in its library, so Steam will not provide the files. Sign in with the account you played Rec Room on.",
        SteamProblemKind.BuildUnavailable =>
            "Steam did not provide this older version of the game to your account. Try again later. If it keeps happening, ask for help on Discord.",
        SteamProblemKind.NoConnection =>
            "Steam could not be reached. Check your internet connection, and any VPN or firewall, then try again.",
        SteamProblemKind.SteamUnavailable =>
            "Steam is busy or down for maintenance. Wait a few minutes, then try again.",
        SteamProblemKind.MissingDotNet =>
            "Windows is missing a Microsoft component that the Steam download tool needs. Install the \".NET Runtime\" (x64) from microsoft.com, restart your PC, and try again.",
        SteamProblemKind.MissingVisualCpp =>
            "Windows is missing a Microsoft component that the Steam download tool needs. Install the \"Visual C++ Redistributable\" (x64) from microsoft.com, restart your PC, and try again.",
        SteamProblemKind.DiskFull =>
            "Your disk is full, so the download stopped. Free up some space, or choose a folder on another drive in Settings, then try again.",
        SteamProblemKind.FolderAccess =>
            "Windows did not let the download save files in the install folder. Choose another folder in Settings, or check that your antivirus is not protecting this one, then try again.",
        SteamProblemKind.FileInUse =>
            "A game file is open in another program. Close Rec Room and try again.",
        SteamProblemKind.ToolBlocked =>
            "Your antivirus or Windows blocked the Steam download tool. Open Windows Security, then Protection history, allow it, and try again.",
        SteamProblemKind.Cancelled =>
            "Steam sign-in was cancelled.",
        _ =>
            "The Steam download did not finish. Try again."
    };

    [GeneratedRegex(@"(?:with result|Unable to login to Steam3:|Unable to get license list:)\s+(?<result>[A-Za-z0-9]+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SignInResult();

    [GeneratedRegex(@"\b(?:(?<host>hostfxr|hostpolicy|coreclr)|vcruntime\w*|msvcp\w*|ucrtbase|api-ms-win-crt[\w-]*)(?:\.dll)?\b.*(?:not found|could not be found|is missing|unable to load)|unable to load .*\b(?:vcruntime|msvcp|ucrtbase|api-ms-win-crt)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MissingLibrary();
}
