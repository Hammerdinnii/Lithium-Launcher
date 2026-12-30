using System.Net;
using BepInEx.Logging;

namespace LithiumGameplay;

internal sealed class GameplayFeed
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    private readonly ManualLogSource _log;
    private readonly GameplayConfigClient _client;

    public GameplayFeed(Uri server, ManualLogSource log)
    {
        _log = log;
        var http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None
        });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("LithiumGameplay/1.1.0");
        _client = new GameplayConfigClient(http, server);
    }

    public GameplayConfig? Current => _client.Current;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        ConfigRefresh? last = null;
        try
        {
            while (true)
            {
                var refresh = await _client.RefreshAsync(cancellationToken).ConfigureAwait(false);
                if (refresh != last)
                {
                    Report(refresh, isFirst: last is null);
                }

                last = refresh;
                await Task.Delay(Interval, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _log.LogWarning($"Live info stopped updating: {exception.Message}");
        }
    }

    private void Report(ConfigRefresh refresh, bool isFirst)
    {
        if (refresh == ConfigRefresh.Unavailable)
        {
            _log.LogInfo("Live info is not available right now. The overlay tries again by itself.");
        }
        else if (refresh == ConfigRefresh.Updated && Current is { } config)
        {
            _log.LogInfo($"Live info {(isFirst ? "loaded" : "updated")}: season {config.Season?.Id ?? "none"}, {config.Mutators.Count} room rules, {config.Mutators.Count(mutator => mutator.Enabled)} active.");
        }
    }
}
