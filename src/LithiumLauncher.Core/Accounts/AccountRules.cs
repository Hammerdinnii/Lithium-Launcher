using System.Text;

namespace LithiumLauncher.Core.Accounts;

public static class AccountRules
{
    public const int MinUsername = 3;
    public const int MaxUsername = 20;
    public const int MinPassword = 8;
    public const int MaxPassword = 128;

    public static string? FindUsernameProblem(string username)
    {
        var name = username.Trim();
        return name switch
        {
            "" => "Pick a username.",
            _ when name.Contains('.') => "Dots are not allowed. Use letters, numbers, _ or - instead.",
            _ when !name.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') => "Use only letters, numbers, _ and -.",
            { Length: > MaxUsername } => $"Use at most {MaxUsername} characters.",
            _ when !char.IsAsciiLetterOrDigit(name[0]) => "Start with a letter or a number.",
            { Length: < MinUsername } => $"Use at least {MinUsername} characters.",
            _ when name.All(char.IsAsciiDigit) => "Use at least one letter.",
            _ => null
        };
    }

    public static string? FindPasswordProblem(string password, string username)
    {
        var length = password.EnumerateRunes().Count();
        return length switch
        {
            0 => "Pick a password.",
            < MinPassword => $"Use at least {MinPassword} characters.",
            > MaxPassword => $"Use at most {MaxPassword} characters.",
            _ when password.EnumerateRunes().All(rune => Rune.IsWhiteSpace(rune) || Rune.IsControl(rune)) => "A password of spaces alone is not allowed.",
            _ when Simplify(username) is { Length: > 0 } name && Simplify(password) == name => "Your password cannot be the same as your username.",
            _ => null
        };
    }

    public static string? FindConfirmationProblem(string password, string confirmation) =>
        string.Equals(password, confirmation, StringComparison.Ordinal) ? null
        : confirmation.Length == 0 ? "Type your password again."
        : "The two passwords are not the same.";

    private static string Simplify(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
