using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace LithiumGameplay;

internal sealed record SignedAnswer(HttpStatusCode? Status, JsonElement? Body, TimeSpan Latency)
{
    public bool IsSuccess => Status is { } status && (int)status is >= 200 and < 300;
}

internal sealed class SignedRequests
{
    public const int MaxBytes = 256 * 1024;

    private readonly HttpClient _http;
    private readonly Uri _server;

    public SignedRequests(HttpClient http, Uri server)
    {
        if (!server.IsAbsoluteUri || server.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Requests with a login need an HTTPS address.", nameof(server));
        }

        (_http, _server) = (http, new Uri(server.GetLeftPart(UriPartial.Authority) + "/lithium/"));
    }

    public async Task<SignedAnswer> SendAsync(HttpMethod method, string path, byte[]? body, SessionToken token, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(_server, path));
            request.Headers.Authorization = token.ToHeader();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body is not null)
            {
                request.Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            var content = await ServerHttp.ReadAsync(response, MaxBytes, deadline.Token).ConfigureAwait(false);
            return new SignedAnswer(response.StatusCode, Parse(content, token), clock.Elapsed);
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new SignedAnswer(null, null, clock.Elapsed);
        }
    }

    private static JsonElement? Parse(ReadOnlyMemory<byte> content, SessionToken token)
    {
        try
        {
            using var document = JsonDocument.Parse(content, JsonFields.Options);
            return token.IsPartOf(document.RootElement.GetRawText()) ? null : document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
