using System.Net.Http.Headers;

namespace LithiumGameplay;

// Holds the login of the game for one request. It never turns into text by accident.
public sealed class SessionToken
{
    private const int MaxLength = 16 * 1024;

    private readonly string _value;

    private SessionToken(string value) => _value = value;

    public static SessionToken? Create(string? value) =>
        value is { Length: > 0 and <= MaxLength } && value.All(IsTokenCharacter) ? new SessionToken(value) : null;

    public override string ToString() => "(hidden)";

    internal AuthenticationHeaderValue ToHeader() => new("Bearer", _value);

    internal bool IsPartOf(string text) => text.Contains(_value, StringComparison.Ordinal);

    private static bool IsTokenCharacter(char character) => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' || "-._~+/=".Contains(character);
}
