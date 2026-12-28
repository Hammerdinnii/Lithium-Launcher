using System.Security.Cryptography;

namespace LithiumLauncher.Core.Components;

public readonly record struct DownloadProgress(long BytesReceived, long TotalBytes)
{
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Clamp((double)BytesReceived / TotalBytes, 0, 1);
}

public sealed class ComponentStore(HttpClient httpClient, AppPaths paths)
{
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    public string GetCachePath(ComponentDescriptor component) =>
        Path.Combine(paths.ComponentCache, component.Sha256.ToLowerInvariant() + (component.Kind == ComponentKind.Zip ? ".zip" : ".bin"));

    public async Task<FileStream?> TryOpenCachedAsync(ComponentDescriptor component, CancellationToken cancellationToken = default)
    {
        var path = GetCachePath(component);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return await ComponentVerifier.OpenVerifiedAsync(component, path, cancellationToken).ConfigureAwait(false);
        }
        catch (ComponentIntegrityException)
        {
            File.Delete(path);
            return null;
        }
    }

    public async Task<FileStream> OpenAsync(
        ComponentDescriptor component,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (await TryOpenCachedAsync(component, cancellationToken).ConfigureAwait(false) is { } cached)
        {
            return cached;
        }

        var path = GetCachePath(component);
        await DownloadAsync(component, path, progress, cancellationToken).ConfigureAwait(false);
        return await ComponentVerifier.OpenVerifiedAsync(component, path, cancellationToken).ConfigureAwait(false);
    }

    private async Task DownloadAsync(
        ComponentDescriptor component,
        string destination,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(paths.ComponentCache);
        var partial = $"{destination}.{Guid.NewGuid():N}.partial";
        try
        {
            var actual = await StreamToFileAsync(component, partial, progress, cancellationToken).ConfigureAwait(false);
            ComponentVerifier.Require(component, actual);
            File.Move(partial, destination, overwrite: true);
        }
        catch (HttpRequestException exception)
        {
            throw new LauncherException($"{component.DisplayName} could not be downloaded. Check your connection and try again.", exception);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private async Task<string> StreamToFileAsync(
        ComponentDescriptor component,
        string partial,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(StallTimeout);
        try
        {
            using var response = await httpClient
                .GetAsync(component.Url, HttpCompletionOption.ResponseHeadersRead, stall.Token)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using var target = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            long received = 0;
            int read;
            while ((read = await ReadFromNetworkAsync(source, buffer, stall.Token).ConfigureAwait(false)) > 0)
            {
                received += read;
                if (received > component.SizeBytes)
                {
                    throw new LauncherException($"{component.DisplayName} is larger than its pinned size and was rejected.");
                }

                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                progress?.Report(new DownloadProgress(received, component.SizeBytes));
                stall.CancelAfter(StallTimeout);
            }

            return Sha256Hash.Format(hash.GetHashAndReset());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LauncherException($"The download of {component.DisplayName} stalled. Try again.");
        }
    }

    private static async Task<int> ReadFromNetworkAsync(Stream source, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new HttpRequestException("The connection was interrupted.", exception);
        }
    }
}
