namespace LithiumLauncher.Core.Components;

public sealed class ComponentIntegrityException(string component, string expected, string actual)
    : LauncherException($"{component} did not match its pinned SHA-256 and was rejected. Expected {expected}, got {actual}.")
{
    public string Expected { get; } = expected;

    public string Actual { get; } = actual;
}

public static class ComponentVerifier
{
    public static void Require(ComponentDescriptor component, string actualSha256)
    {
        if (!Sha256Hash.Matches(component.Sha256, actualSha256))
        {
            throw new ComponentIntegrityException(component.DisplayName, component.Sha256, actualSha256);
        }
    }

    public static async Task<bool> MatchesAsync(ComponentDescriptor component, string path, CancellationToken cancellationToken = default) =>
        File.Exists(path)
        && Sha256Hash.Matches(component.Sha256, await Sha256Hash.ComputeFileAsync(path, cancellationToken).ConfigureAwait(false));

    public static async Task<FileStream> OpenVerifiedAsync(ComponentDescriptor component, string path, CancellationToken cancellationToken = default)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        try
        {
            Require(component, await Sha256Hash.ComputeAsync(stream, cancellationToken).ConfigureAwait(false));
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
