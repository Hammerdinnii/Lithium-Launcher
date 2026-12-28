using System.Net;

namespace LithiumLauncher.Core;

public static class LauncherHttp
{
    public const int MaxStatusResponseBytes = 64 * 1024;

    public static HttpClient CreateDownloadClient() => Configure(new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }));

    public static HttpClient CreateStatusClient() => Configure(new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }));

    internal static async Task<ReadOnlyMemory<byte>> ReadLimitedAsync(this HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxStatusResponseBytes)
            {
                throw new IOException("The response is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static HttpClient Configure(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"LithiumRR-Launcher/{BuildInfo.Version}");
        return client;
    }
}
