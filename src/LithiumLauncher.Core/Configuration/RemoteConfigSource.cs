using System.Text.Json;
using LithiumLauncher.Core.Diagnostics;

namespace LithiumLauncher.Core.Configuration;

public sealed class RemoteConfigSource(HttpClient httpClient, AppPaths paths, ILauncherLog log, TimeSpan? timeout = null)
{
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(5);

    public async Task<RemoteConfig?> FetchAsync(string? serverUrl, CancellationToken cancellationToken = default)
    {
        if (ServerUrlPolicy.Evaluate(serverUrl).Address is not { } address)
        {
            return null;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        RemoteConfig config;
        try
        {
            using var response = await httpClient
                .GetAsync(new Uri(address, "launcher/config.json"), HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            config = RemoteConfig.Parse(await response.ReadLimitedAsync(deadline.Token).ConfigureAwait(false), address);
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        var lasting = config with { Announcement = null };
        if (LoadCached(serverUrl) != lasting)
        {
            SaveCache(address, lasting);
        }

        return config;
    }

    public RemoteConfig? LoadCached(string? serverUrl)
    {
        if (ServerUrlPolicy.Evaluate(serverUrl).Address is not { } address)
        {
            return null;
        }

        try
        {
            var cached = JsonSerializer.Deserialize<CacheFile>(File.ReadAllBytes(paths.RemoteConfigCache));
            return cached?.Config is { } config && string.Equals(cached.Server, ServerUrlPolicy.ToOrigin(address), StringComparison.OrdinalIgnoreCase)
                ? RemoteConfig.Parse(JsonSerializer.SerializeToUtf8Bytes(config), address)
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void SaveCache(Uri address, RemoteConfig config)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(paths.RemoteConfigCache)!);
            var temporary = paths.RemoteConfigCache + ".tmp";
            using var content = JsonDocument.Parse(config.ToUtf8Json());
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(new CacheFile(ServerUrlPolicy.ToOrigin(address), content.RootElement)));
            File.Move(temporary, paths.RemoteConfigCache, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Warn("The server's launcher config could not be saved for offline use.");
        }
    }

    private sealed record CacheFile(string? Server, JsonElement? Config);
}
