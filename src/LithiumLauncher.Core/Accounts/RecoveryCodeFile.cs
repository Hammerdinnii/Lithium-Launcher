using System.Globalization;
using System.Text;

namespace LithiumLauncher.Core.Accounts;

public static class RecoveryCodeFile
{
    private const string NewLine = "\r\n";

    public static string FindName(NewAccount account)
    {
        var name = string.Concat(account.Username.Where(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-').Take(AccountRules.MaxUsername));
        return $"lithiumrr-recovery-codes-{(name.Length == 0 ? "account" : name)}.txt";
    }

    public static string FormatCodes(NewAccount account) => string.Join(NewLine, account.RecoveryCodes);

    public static string Format(NewAccount account, Uri? server, DateTimeOffset now)
    {
        string[] lines =
        [
            "LithiumRR recovery codes",
            "",
            $"Username: {account.Username}",
            $"Made on: {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
            "",
            .. account.RecoveryCodes,
            "",
            "Each code works once. If you forget your password, use one here to set a new one:",
            server is null ? "the LithiumRR website, under Account, Recover" : new Uri(server, "account/recover").ToString(),
            "",
            "Keep this file private. Anyone who has a code can take over your account."
        ];
        return string.Join(NewLine, lines) + NewLine;
    }

    public static async Task SaveAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
