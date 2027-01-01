using System.Net;
using System.Text;
using System.Text.Json;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Plugins;

namespace LithiumLauncher.Core.Updates;

public sealed record UpdateRequest(string Version)
{
    public string? DownloadUrl { get; init; }

    public string? Sha256 { get; init; }

    public Uri? Server { get; init; }
}

public sealed record LauncherRelease(string Version, Uri Address, string Sha256, long? SizeBytes);

public sealed class ReleaseFinder(HttpClient httpClient, TimeSpan? timeout = null)
{
    public const string ChecksumsName = "SHA256SUMS.txt";

    public const string NoChecksum = "This release has no SHA-256 checksum for the launcher, so the update was not downloaded.";

    public const string Untrusted = "The update was sent to a site this launcher does not trust, so it was not downloaded.";

    private const int MaxReleaseBytes = 1024 * 1024;
    private const int MaxRedirects = 5;

    private static readonly string[] AssetNames = [BuildInfo.ReleaseAssetName, "LithiumRR-Launcher.exe"];

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(20);

    public async Task<LauncherRelease> FindAsync(UpdateRequest request, CancellationToken cancellationToken = default)
    {
        if (request is { DownloadUrl: not null, Sha256: not null })
        {
            return ReadDirect(request);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            return await FindOnGitHubAsync(request.Version, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LauncherException("GitHub did not answer in time. Check your connection and try again.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new LauncherException("The release could not be read from GitHub. Check your connection and try again.", exception);
        }
        catch (JsonException exception)
        {
            throw new LauncherException("GitHub sent an answer the launcher does not understand. Try again later.", exception);
        }
    }

    internal static async Task<HttpResponseMessage> OpenAsync(HttpClient httpClient, Uri address, Uri? server, CancellationToken cancellationToken)
    {
        for (var redirects = 0; ; redirects++)
        {
            if (!PluginSource.IsAllowedForUpdate(address, server))
            {
                throw new LauncherException(Untrusted);
            }

            var response = await SendAsync(httpClient, address, cancellationToken).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))
            {
                if (response.IsSuccessStatusCode)
                {
                    return response;
                }

                response.Dispose();
                throw new LauncherException($"The update could not be downloaded, because the site answered with HTTP {(int)response.StatusCode}. Try again later.");
            }

            var next = response.Headers.Location is { } location ? new Uri(address, location) : null;
            response.Dispose();
            if (next is null || redirects == MaxRedirects)
            {
                throw new LauncherException(Untrusted);
            }

            address = next;
        }
    }

    private static LauncherRelease ReadDirect(UpdateRequest request)
    {
        if (!Uri.TryCreate(request.DownloadUrl, UriKind.Absolute, out var address) || !PluginSource.IsAllowedForUpdate(address, request.Server))
        {
            throw new LauncherException(Untrusted);
        }

        return Sha256Hash.IsPinned(request.Sha256) && !request.Sha256!.Any(char.IsAsciiLetterUpper)
            ? new LauncherRelease(request.Version, address, request.Sha256!, null)
            : throw new LauncherException(NoChecksum);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient httpClient, Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.UserAgent.ParseAdd($"LithiumRR-Launcher/{BuildInfo.Version}");
        return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    private async Task<LauncherRelease> FindOnGitHubAsync(string version, CancellationToken cancellationToken)
    {
        var tag = $"v{version}";
        var release = await ReadReleaseAsync(tag, cancellationToken).ConfigureAwait(false);
        var assets = (release.Assets ?? []).Where(asset => asset.Name is not null).ToArray();
        var program = AssetNames.Select(name => FindAsset(assets, name)).FirstOrDefault(asset => asset is not null)
            ?? throw new LauncherException($"Version {version} has no Windows launcher on its release page yet. Try again later.");
        var sha256 = await ReadChecksumAsync(assets, program.Name!, tag, cancellationToken).ConfigureAwait(false)
            ?? throw new LauncherException(NoChecksum);
        return new LauncherRelease(version, GetAddress(program, tag), sha256, program.Size);
    }

    private async Task<Release> ReadReleaseAsync(string tag, CancellationToken cancellationToken)
    {
        var address = new Uri($"https://api.github.com/repos/{BuildInfo.RepositorySlug}/releases/tags/{tag}");
        using var response = await SendAsync(httpClient, address, cancellationToken).ConfigureAwait(false);
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                break;
            case HttpStatusCode.NotFound:
                throw new LauncherException($"Version {tag[1..]} is not on the release page yet. Try again later.");
            case HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests:
                throw new LauncherException("GitHub is limiting requests from your network right now. Try again in an hour, or use the release page.");
            default:
                throw new LauncherException($"GitHub answered with HTTP {(int)response.StatusCode}. Try again later.");
        }

        var content = await response.ReadLimitedAsync(MaxReleaseBytes, cancellationToken).ConfigureAwait(false);
        var release = JsonSerializer.Deserialize<Release>(content.Span, Options);
        return release is { Draft: false } && release.TagName == tag ? release : throw new JsonException("The answer is not about the expected release.");
    }

    private async Task<string?> ReadChecksumAsync(Asset[] assets, string programName, string tag, CancellationToken cancellationToken)
    {
        if (FindAsset(assets, ChecksumsName) is { } list)
        {
            return ChecksumList.Find(await ReadTextAsync(GetAddress(list, tag), cancellationToken).ConfigureAwait(false), programName);
        }

        return FindAsset(assets, $"{programName}.sha256") is { } single
            ? ChecksumList.FindSingle(await ReadTextAsync(GetAddress(single, tag), cancellationToken).ConfigureAwait(false), programName)
            : null;
    }

    private async Task<string> ReadTextAsync(Uri address, CancellationToken cancellationToken)
    {
        using var response = await OpenAsync(httpClient, address, null, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString((await response.ReadLimitedAsync(cancellationToken).ConfigureAwait(false)).Span);
    }

    private static Asset? FindAsset(Asset[] assets, string name) =>
        Array.Find(assets, asset => string.Equals(asset.Name, name, StringComparison.OrdinalIgnoreCase));

    private static Uri GetAddress(Asset asset, string tag) =>
        Uri.TryCreate(asset.BrowserDownloadUrl, UriKind.Absolute, out var address)
        && PluginSource.IsAllowedForUpdate(address, null)
        && address.AbsoluteUri.StartsWith($"{BuildInfo.RepositoryUrl}/releases/download/{tag}/", StringComparison.OrdinalIgnoreCase)
            ? address
            : throw new LauncherException(Untrusted);

    private sealed record Release(string? TagName, bool Draft, Asset[]? Assets);

    private sealed record Asset(string? Name, string? BrowserDownloadUrl, long? Size);
}
