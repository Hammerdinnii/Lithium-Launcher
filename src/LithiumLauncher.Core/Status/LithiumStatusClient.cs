using System.Text.Json;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.Core.Status;

public sealed class LithiumStatusClient(HttpClient httpClient, TimeSpan? timeout = null)
{
    public const int MaxResponseBytes = 64 * 1024;

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(5);

    public async Task<ServerStatus> GetStatusAsync(string? serverUrl, CancellationToken cancellationToken = default)
    {
        var evaluation = ServerUrlPolicy.Evaluate(serverUrl);
        if (evaluation.Address is not { } address)
        {
            return ServerStatus.NotConfigured(evaluation.Error);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);

        var statusTask = ReadStatusAsync(new Uri(address, "status.json"), deadline.Token);
        var healthTask = ReadHealthAsync(new Uri(address, "health"), deadline.Token);
        await Task.WhenAll(statusTask, healthTask).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var (status, failure) = await statusTask.ConfigureAwait(false);
        var healthy = await healthTask.ConfigureAwait(false);
        return (status, healthy) switch
        {
            ({ State: ServerState.Online } online, false) => online with
            {
                State = ServerState.Degraded,
                Message = online.Message ?? "The server reports a health problem."
            },
            ({ } known, _) => known,
            (null, true) => new ServerStatus
            {
                State = ServerState.Degraded,
                Message = "The server is up, but live details are unavailable."
            },
            _ => ServerStatus.Offline(failure ?? "The server could not be reached.")
        };
    }

    private async Task<(ServerStatus? Status, string? Failure)> ReadStatusAsync(Uri address, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(address, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (null, $"The server answered with HTTP {(int)response.StatusCode}.");
            }

            return (StatusParser.ParseStatus(await ReadLimitedAsync(response, cancellationToken).ConfigureAwait(false)), null);
        }
        catch (OperationCanceledException)
        {
            return (null, "The server did not answer in time.");
        }
        catch (HttpRequestException)
        {
            return (null, "The server could not be reached.");
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            return (null, "The server sent a status response the launcher could not read.");
        }
    }

    private async Task<bool?> ReadHealthAsync(Uri address, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(address, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return StatusParser.ParseHealth(await ReadLimitedAsync(response, cancellationToken).ConfigureAwait(false)) ? true : null;
            }

            return (int)response.StatusCode >= 500 ? false : null;
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException)
        {
            return null;
        }
    }

    private Task<HttpResponseMessage> SendAsync(Uri address, CancellationToken cancellationToken) =>
        httpClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    private static async Task<ReadOnlyMemory<byte>> ReadLimitedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw new IOException("The response is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
