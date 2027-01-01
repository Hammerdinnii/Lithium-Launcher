using System.Net;
using System.Net.Http.Json;
using LithiumLauncher.Core;

namespace UpdatePreview;

internal sealed class LocalRelease(string folder) : HttpMessageHandler
{
    public const string Server = "https://preview.lithium.test";

    private const string Cdn = "https://release-assets.githubusercontent.com/preview/";

    private readonly DirectoryInfo _release = new DirectoryInfo(Path.Combine(folder, "release")).GetDirectories("v*").Single();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var address = request.RequestUri!.AbsoluteUri;
        var downloads = $"{BuildInfo.RepositoryUrl}/releases/download/{_release.Name}/";
        return Task.FromResult(address switch
        {
            $"{Server}/launcher/config.json" => Json(new { readyForPlay = false, latestLauncherVersion = _release.Name }),
            _ when address == $"https://api.github.com/repos/{BuildInfo.RepositorySlug}/releases/tags/{_release.Name}" => Json(new
            {
                tag_name = _release.Name,
                assets = _release.GetFiles().Select(file => new { name = file.Name, size = file.Length, browser_download_url = downloads + file.Name })
            }),
            _ when address.StartsWith(downloads, StringComparison.Ordinal) =>
                new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(Cdn + address[downloads.Length..]) } },
            _ when address.StartsWith(Cdn, StringComparison.Ordinal) => Send(Path.Combine(_release.FullName, Path.GetFileName(address))),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
    }

    private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

    private static HttpResponseMessage Send(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new SlowStream(file)) { Headers = { ContentLength = file.Length } } };
    }
}

internal sealed class SlowStream(Stream inner) : Stream
{
    private const int ChunkBytes = 512 * 1024;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(15);

    private int _sent;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_sent >= ChunkBytes)
        {
            _sent = 0;
            await Task.Delay(Pause, cancellationToken);
        }

        var read = await inner.ReadAsync(buffer, cancellationToken);
        _sent += read;
        return read;
    }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
