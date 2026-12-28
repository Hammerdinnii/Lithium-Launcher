using System.Security.Cryptography;

namespace LithiumLauncher.Core.Components;

public static class Sha256Hash
{
    public static bool IsPinned(string? value) =>
        value is { Length: 64 }
        && value.All(char.IsAsciiHexDigit)
        && value.Any(character => character != '0');

    public static bool Matches(string? left, string? right) =>
        IsPinned(left) && IsPinned(right) && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    public static async Task<string> ComputeAsync(Stream stream, CancellationToken cancellationToken = default) =>
        Format(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));

    public static async Task<string> ComputeFileAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, useAsync: true);
        return await ComputeAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    public static string Format(byte[] hash) => Convert.ToHexString(hash).ToLowerInvariant();
}
