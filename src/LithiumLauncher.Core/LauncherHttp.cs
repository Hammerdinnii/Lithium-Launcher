using System.Net;

namespace LithiumLauncher.Core;

public static class LauncherHttp
{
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

    private static HttpClient Configure(HttpClient client)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"LithiumRR-Launcher/{BuildInfo.Version}");
        return client;
    }
}
