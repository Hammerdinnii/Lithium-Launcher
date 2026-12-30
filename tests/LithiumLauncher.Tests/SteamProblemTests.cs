using LithiumLauncher.Core;
using LithiumLauncher.Core.Steam;

namespace LithiumLauncher.Tests;

public sealed class SteamProblemTests
{
    [Theory]
    [InlineData("Failed to authenticate with Steam: Authentication failed with result InvalidPassword.", SteamProblemKind.WrongPassword)]
    [InlineData("Unable to login to Steam3: InvalidPassword", SteamProblemKind.WrongPassword)]
    [InlineData("Failed to authenticate with Steam: Authentication failed with result TwoFactorCodeMismatch.", SteamProblemKind.WrongGuardCode)]
    [InlineData("Unable to login to Steam3: InvalidLoginAuthCode", SteamProblemKind.WrongGuardCode)]
    [InlineData("Unable to login to Steam3: ExpiredLoginAuthCode", SteamProblemKind.SignInExpired)]
    [InlineData("Failed to authenticate with Steam: Failed to poll status with result Expired.", SteamProblemKind.SignInExpired)]
    [InlineData("Failed to authenticate with Steam: Authentication failed with result RateLimitExceeded.", SteamProblemKind.RateLimited)]
    [InlineData("Failed to authenticate with Steam: Authentication failed with result AccountLoginDeniedThrottle.", SteamProblemKind.RateLimited)]
    [InlineData("Failed to authenticate with Steam: Failed to poll status with result FileNotFound.", SteamProblemKind.SignInExpired)]
    [InlineData("Failed to authenticate with Steam: Failed to poll status with result AccessDenied.", SteamProblemKind.NotApproved)]
    [InlineData("Unable to login to Steam3: AccountDisabled", SteamProblemKind.AccountRestricted)]
    [InlineData("Unable to login to Steam3: TryAnotherCM", SteamProblemKind.SteamUnavailable)]
    [InlineData("App 471710 (Rec Room) is not available from this account.", SteamProblemKind.NotOwned)]
    [InlineData("Depot 471711 is not available from this account.", SteamProblemKind.NotOwned)]
    [InlineData("No valid depot key for 471711, unable to download.", SteamProblemKind.NotOwned)]
    [InlineData("No manifest request code was returned for depot 471711 from app 471710, manifest 6426603215211043630", SteamProblemKind.BuildUnavailable)]
    [InlineData("Unable to download manifest 6426603215211043630 for depot 471711", SteamProblemKind.BuildUnavailable)]
    [InlineData("Depot 471711 not listed for app 471710", SteamProblemKind.BuildUnavailable)]
    [InlineData("Could not connect to Steam after 10 tries", SteamProblemKind.NoConnection)]
    [InlineData("Download failed to due to an unhandled exception: Failed to retrieve any download servers.", SteamProblemKind.NoConnection)]
    [InlineData("Download failed to due to an unhandled exception: No such host is known.", SteamProblemKind.NoConnection)]
    [InlineData("Download failed to due to an unhandled exception: The SSL connection could not be established, see inner exception.", SteamProblemKind.NoConnection)]
    [InlineData("No connection could be made because the target machine actively refused it. (media.steampowered.com:443)", SteamProblemKind.NoConnection)]
    [InlineData("An existing connection was forcibly closed by the remote host.", SteamProblemKind.ConnectionLost)]
    [InlineData("Encountered 403 for depot manifest 471711 6426603215211043630. Aborting.", null)]
    [InlineData("Unable to login to Steam3: ServiceUnavailable", SteamProblemKind.SteamUnavailable)]
    [InlineData("Unable to get license list: Timeout ", SteamProblemKind.SteamUnavailable)]
    [InlineData("Lost connection to Steam. Reconnecting", SteamProblemKind.ConnectionLost)]
    [InlineData("Connection to Steam failed. Trying again (#3)...", SteamProblemKind.ConnectionLost)]
    [InlineData("Connection timeout downloading chunk 0a1b2c", SteamProblemKind.ConnectionLost)]
    [InlineData("Encountered unexpected error downloading chunk 0a1b2c: The SSL connection could not be established", SteamProblemKind.ConnectionLost)]
    [InlineData("Failed to find any server with chunk 0a1b2c for depot 471711. Aborting.", SteamProblemKind.ConnectionLost)]
    [InlineData("You must install .NET to run this application.", SteamProblemKind.MissingDotNet)]
    [InlineData("You must install or update .NET to run this application.", SteamProblemKind.MissingDotNet)]
    [InlineData("A fatal error occurred. The required library hostfxr.dll could not be found.", SteamProblemKind.MissingDotNet)]
    [InlineData("The code execution cannot proceed because VCRUNTIME140.dll was not found.", SteamProblemKind.MissingVisualCpp)]
    [InlineData("The program can't start because api-ms-win-crt-runtime-l1-1-0.dll is missing from your computer.", SteamProblemKind.MissingVisualCpp)]
    [InlineData("Failed to allocate file C:\\Game\\GameAssembly.dll: There is not enough space on the disk.", SteamProblemKind.DiskFull)]
    [InlineData("Failed to allocate file C:\\Game\\GameAssembly.dll: Access is denied.", SteamProblemKind.FolderAccess)]
    [InlineData("Error: Unable to create install directories!", SteamProblemKind.FolderAccess)]
    [InlineData("Download failed to due to an unhandled exception: Access to the path 'C:\\Game' is denied.", SteamProblemKind.FolderAccess)]
    [InlineData("The process cannot access the file because it is being used by another process.", SteamProblemKind.FileInUse)]
    [InlineData("Operation did not complete successfully because the file contains a virus or potentially unwanted software.", SteamProblemKind.ToolBlocked)]
    [InlineData("Unable to login to Steam3: LoggedInElsewhere", SteamProblemKind.SignInFailed)]
    [InlineData("Error: InitializeSteam failed", SteamProblemKind.SignInFailed)]
    public void ToolOutputIsTranslated(string line, SteamProblemKind? expected) => Assert.Equal(expected, SteamProblem.FromLine(line)?.Kind);

    [Theory]
    [InlineData("Disconnected from Steam")]
    [InlineData("Connecting to Steam3... Done!")]
    [InlineData("Got 214 licenses for account!")]
    [InlineData("Got depot key for 471711 result: OK")]
    [InlineData(" 25.00% C:\\Game\\RecRoom_Data\\Plugins\\x86_64\\msvcp140.dll")]
    [InlineData("Pre-allocating C:\\Game\\vcruntime140.dll")]
    [InlineData("Validating C:\\Game\\api-ms-win-crt-runtime-l1-1-0.dll")]
    [InlineData("Total downloaded: 4 bytes (4 bytes uncompressed) from 1 depots")]
    public void OrdinaryOutputIsNotAProblem(string line) => Assert.Null(SteamProblem.FromLine(line));

    [Theory]
    [InlineData(0x80008096, SteamProblemKind.MissingDotNet)]
    [InlineData(0x80008083, SteamProblemKind.MissingDotNet)]
    [InlineData(0xC0000135, SteamProblemKind.MissingVisualCpp)]
    [InlineData(0xC000007B, SteamProblemKind.MissingVisualCpp)]
    [InlineData(1, SteamProblemKind.ToolStopped)]
    [InlineData(0xE0434352, SteamProblemKind.ToolStopped)]
    public void ExitCodesAreTranslated(uint exitCode, SteamProblemKind expected) =>
        Assert.Equal(expected, SteamProblem.FromExitCode(unchecked((int)exitCode)).Kind);

    [Theory]
    [InlineData(225, SteamProblemKind.ToolBlocked)]
    [InlineData(5, SteamProblemKind.ToolBlocked)]
    [InlineData(1260, SteamProblemKind.ToolBlocked)]
    [InlineData(126, SteamProblemKind.MissingVisualCpp)]
    [InlineData(2, SteamProblemKind.ToolBlocked)]
    public void StartErrorsAreTranslated(int windowsError, SteamProblemKind expected) =>
        Assert.Equal(expected, SteamProblem.FromStartError(windowsError).Kind);

    [Fact]
    public void EveryProblemTellsThePlayerWhatToDo()
    {
        var messages = Enum.GetValues<SteamProblemKind>()
            .Where(kind => kind != SteamProblemKind.Cancelled)
            .Select(kind => SteamProblem.For(kind).Message)
            .ToArray();

        Assert.Equal(messages.Length, messages.Distinct(StringComparer.Ordinal).Count());
        Assert.All(messages, message =>
        {
            Assert.Matches(@"(?i)\b(try again|sign in with|wait)\b", message);
            Assert.DoesNotMatch(@"DepotDownloader|EResult|depot|manifest|chunk|exception", message);
        });
    }

    [Fact]
    public void TheMostSpecificReasonWins()
    {
        var generic = SteamProblem.For(SteamProblemKind.SignInFailed);
        var connection = SteamProblem.For(SteamProblemKind.ConnectionLost);
        var password = SteamProblem.For(SteamProblemKind.WrongPassword);

        Assert.True(password.Outranks(generic));
        Assert.True(password.Outranks(connection));
        Assert.False(generic.Outranks(password));
        Assert.False(SteamProblem.For(SteamProblemKind.DiskFull).Outranks(password));
        Assert.True(generic.Outranks(null));
    }

    public static TheoryData<Exception, string> FileProblems => new()
    {
        { new IOException("x", unchecked((int)0x80070070)), FileProblem.DiskFull },
        { new IOException("x", unchecked((int)0x80070020)), FileProblem.InUse },
        { new IOException("x", unchecked((int)0x800700E1)), FileProblem.Antivirus },
        { new DirectoryNotFoundException(), FileProblem.DriveGone },
        { new FileNotFoundException(), FileProblem.Antivirus },
        { new UnauthorizedAccessException(), FileProblem.NoAccess },
        { new System.ComponentModel.Win32Exception(225), FileProblem.Antivirus },
        { new IOException("x"), FileProblem.Unknown }
    };

    [Theory]
    [MemberData(nameof(FileProblems))]
    public void FileErrorsAreTranslated(Exception exception, string expected) => Assert.Equal(expected, FileProblem.Describe(exception));
}
