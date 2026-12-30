using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace LithiumGameplay;

public enum ConfigRefresh
{
    Updated,
    Unchanged,
    Unavailable
}

public sealed class GameplayConfigClient
{
    public const string Path = "lithium/gameplay/config";
    public const int MaxBytes = 256 * 1024;

    private readonly HttpClient _http;
    private readonly Uri _address;
    private readonly TimeSpan _timeout;
    private EntityTagHeaderValue? _tag;
    private volatile GameplayConfig? _current;

    public GameplayConfigClient(HttpClient http, Uri server, TimeSpan? timeout = null)
    {
        _http = http;
        _address = new Uri(server, Path);
        _timeout = timeout ?? TimeSpan.FromSeconds(5);
    }

    public GameplayConfig? Current => _current;

    public async Task<ConfigRefresh> RefreshAsync(CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _address);
            if (_tag is not null && _current is not null)
            {
                request.Headers.IfNoneMatch.Add(_tag);
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified && _current is not null)
            {
                return ConfigRefresh.Unchanged;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return ConfigRefresh.Unavailable;
            }

            var config = GameplayConfigParser.Parse(await ReadAsync(response, deadline.Token).ConfigureAwait(false));
            _tag = response.Headers.ETag;
            _current = config;
            return ConfigRefresh.Updated;
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ConfigRefresh.Unavailable;
        }
    }

    private static async Task<ReadOnlyMemory<byte>> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                throw new IOException("The gameplay config is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
