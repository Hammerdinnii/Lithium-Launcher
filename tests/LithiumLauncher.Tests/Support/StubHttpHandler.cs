using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace LithiumLauncher.Tests.Support;

public sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _routes = new(StringComparer.Ordinal);

    public ConcurrentQueue<string> Requests { get; } = new();

    public StubHttpHandler Json(string url, string json, HttpStatusCode status = HttpStatusCode.OK) =>
        Bytes(url, Encoding.UTF8.GetBytes(json), status);

    public StubHttpHandler Bytes(string url, byte[] content, HttpStatusCode status = HttpStatusCode.OK)
    {
        _routes[url] = (_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(content) });
        return this;
    }

    public StubHttpHandler Redirect(string url, string location) =>
        Respond(url, _ => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } });

    public StubHttpHandler Respond(string url, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        _routes[url] = (request, _) => Task.FromResult(respond(request));
        return this;
    }

    public StubHttpHandler Hang(string url)
    {
        _routes[url] = async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        };
        return this;
    }

    public HttpClient CreateClient() => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        Requests.Enqueue(url);
        return _routes.TryGetValue(url, out var route)
            ? route(request, cancellationToken)
            : throw new HttpRequestException("No route to host");
    }
}
