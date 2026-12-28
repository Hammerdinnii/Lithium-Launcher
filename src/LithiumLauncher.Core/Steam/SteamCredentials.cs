namespace LithiumLauncher.Core.Steam;

public sealed class SteamCredentials : IDisposable
{
    private readonly char[] _password;
    private bool _disposed;

    public SteamCredentials(string username, string password)
    {
        username = username.Trim();
        if (!IsValidUsername(username))
        {
            throw new LauncherException("Enter your Steam account name. This is the name you sign in with, not your email or profile name.");
        }

        if (password.Length == 0 || password.Any(char.IsControl))
        {
            throw new LauncherException("Enter your Steam password.");
        }

        if (!password.All(char.IsAscii))
        {
            throw new LauncherException("Steam does not support letters with accents or other special alphabets in passwords. Check what you typed.");
        }

        Username = username;
        _password = password.ToCharArray();
    }

    public string Username { get; private set; }

    internal async Task WritePasswordAsync(TextWriter writer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await writer.WriteAsync(_password).ConfigureAwait(false);
        await writer.WriteAsync('\n').ConfigureAwait(false);
        await writer.FlushAsync().ConfigureAwait(false);
    }

    internal bool PasswordAppearsIn(string text)
    {
        return !_disposed && text.AsSpan().IndexOf(_password.AsSpan(), StringComparison.Ordinal) >= 0;
    }

    public override string ToString() => "SteamCredentials(redacted)";

    public void Dispose()
    {
        Array.Clear(_password);
        Username = "";
        _disposed = true;
    }

    private static bool IsValidUsername(string username) =>
        username.Length is > 0 and <= 64
        && username.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.' or '@')
        && !username.StartsWith('-');
}
