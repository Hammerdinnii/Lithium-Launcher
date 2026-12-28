using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LithiumLauncher.Core.Steam;

public enum DepotPrompt
{
    None,
    Password,
    AuthenticatorCode,
    EmailCode
}

public static partial class DepotDownloaderOutput
{
    public const string UnexplainedSignInFailure = "Steam sign-in did not succeed.";

    public static DepotPrompt MatchPrompt(string pending, out string? emailHint)
    {
        emailHint = null;
        if (PasswordPrompt().IsMatch(pending))
        {
            return DepotPrompt.Password;
        }

        if (AuthenticatorPrompt().IsMatch(pending))
        {
            return DepotPrompt.AuthenticatorCode;
        }

        var email = EmailPrompt().Match(pending);
        if (email.Success)
        {
            emailHint = email.Groups["hint"].Success ? email.Groups["hint"].Value : null;
            return DepotPrompt.EmailCode;
        }

        return DepotPrompt.None;
    }

    public static double? MatchProgress(string line)
    {
        var match = ProgressLine().Match(line);
        if (!match.Success)
        {
            return null;
        }

        var text = match.Groups["percent"].Value.Replace(',', '.');
        return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent)
            ? Math.Clamp(percent / 100d, 0, 1)
            : null;
    }

    public static bool IsRejectedCode(string line) => line.Contains("auth code you have provided is incorrect", StringComparison.OrdinalIgnoreCase);

    public static bool IsMobileConfirmation(string line) => line.Contains("Use the Steam Mobile App to confirm", StringComparison.OrdinalIgnoreCase);

    public static string? MatchFailure(string line)
    {
        if (line.Contains("InvalidPassword", StringComparison.OrdinalIgnoreCase))
        {
            return "Steam rejected that account name or password.";
        }

        if (line.Contains("RateLimitExceeded", StringComparison.OrdinalIgnoreCase)
            || line.Contains("AccountLoginDeniedThrottle", StringComparison.OrdinalIgnoreCase))
        {
            return "Steam is limiting sign-in attempts. Wait about 30 minutes and try again.";
        }

        if (line.Contains("is not available from this account", StringComparison.OrdinalIgnoreCase))
        {
            return "This Steam account does not have Rec Room in its library, so Steam will not provide the files.";
        }

        if (line.Contains("No manifest request code was returned", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Unable to download manifest", StringComparison.OrdinalIgnoreCase))
        {
            return "Steam would not provide this older build to your account.";
        }

        if (line.Contains("Failed to authenticate with Steam", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Unable to login to Steam3", StringComparison.OrdinalIgnoreCase)
            || line.Contains("InitializeSteam failed", StringComparison.OrdinalIgnoreCase))
        {
            return UnexplainedSignInFailure;
        }

        if (line.Contains("Could not connect to Steam", StringComparison.OrdinalIgnoreCase))
        {
            return "Steam could not be reached.";
        }

        return line.Contains("not enough space", StringComparison.OrdinalIgnoreCase)
            ? "There is not enough free disk space to finish the download."
            : null;
    }

    public static async Task PumpAsync(
        TextReader reader,
        Func<string, Task> onLine,
        Func<string, Task<bool>> onPending,
        CancellationToken cancellationToken)
    {
        var buffer = new char[1024];
        var pending = new StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            for (var index = 0; index < read; index++)
            {
                var character = buffer[index];
                if (character is '\n' or '\r')
                {
                    if (pending.Length > 0)
                    {
                        await onLine(StripControlSequences(pending.ToString())).ConfigureAwait(false);
                        pending.Clear();
                    }
                }
                else
                {
                    pending.Append(character);
                }
            }

            if (pending.Length > 0 && await onPending(StripControlSequences(pending.ToString())).ConfigureAwait(false))
            {
                pending.Clear();
            }
        }

        if (pending.Length > 0)
        {
            await onLine(StripControlSequences(pending.ToString())).ConfigureAwait(false);
        }
    }

    private static string StripControlSequences(string text) => ControlSequence().Replace(text, "");

    [GeneratedRegex("Enter account password for \".*\": ?$", RegexOptions.CultureInvariant)]
    private static partial Regex PasswordPrompt();

    [GeneratedRegex(@"enter your 2[- ]factor auth code from your authenticator app: ?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AuthenticatorPrompt();

    [GeneratedRegex(@"enter the (?:auth code sent to the email at (?<hint>\S+)|authentication code sent to your email address): ?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex EmailPrompt();

    [GeneratedRegex(@"^\s*(?<percent>\d{1,3}[.,]\d{2})%\s", RegexOptions.CultureInvariant)]
    private static partial Regex ProgressLine();

    [GeneratedRegex(@"\x1B\][^\x07]*\x07|\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.CultureInvariant)]
    private static partial Regex ControlSequence();
}
