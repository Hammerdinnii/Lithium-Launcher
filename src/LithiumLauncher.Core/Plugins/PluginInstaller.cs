using System.Security.Cryptography;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Install;

namespace LithiumLauncher.Core.Plugins;

public sealed class PluginInstaller(HttpClient httpClient, AppPaths paths, ILauncherLog log, TimeSpan? timeout = null)
{
    public const int MaxBytes = 32 * 1024 * 1024;

    private const int MaxRedirects = 3;

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(60);

    public async Task<IReadOnlyList<string>> SyncAsync(
        string installDirectory,
        ServerPluginList plugins,
        bool includeOptional,
        Uri? server,
        CancellationToken cancellationToken = default)
    {
        var wanted = plugins.GetWanted(includeOptional).ToArray();
        var recorded = (InstallReceipt.Read(installDirectory)?.Plugins ?? []).Where(ServerPlugin.IsSafeId).ToArray();
        if (wanted.Length == 0 && recorded.Length == 0)
        {
            return [];
        }

        InstallReceipt.RecordPlugins(installDirectory, recorded.Concat(wanted.Select(plugin => plugin.Id)));
        foreach (var id in recorded.Except(wanted.Select(plugin => plugin.Id), StringComparer.OrdinalIgnoreCase))
        {
            if (SetAside(installDirectory, id))
            {
                log.Info($"plugin {id}: moved out of the game because the server no longer uses it");
            }
        }

        var skipped = new List<string>();
        foreach (var plugin in wanted)
        {
            if (await EnsureAsync(installDirectory, plugin, server, cancellationToken).ConfigureAwait(false) is { } problem)
            {
                log.Warn($"plugin {plugin.Id}: {problem.InnerException?.Message ?? problem.Message}");
                SetAside(installDirectory, plugin.Id);
                if (plugin.Required)
                {
                    throw problem;
                }

                skipped.Add(plugin.Id);
            }
        }

        InstallReceipt.RecordPlugins(installDirectory, wanted.Select(plugin => plugin.Id).Except(skipped, StringComparer.OrdinalIgnoreCase));
        return skipped;
    }

    private async Task<LauncherException?> EnsureAsync(string installDirectory, ServerPlugin plugin, Uri? server, CancellationToken cancellationToken)
    {
        var component = plugin.ToComponent();
        var target = component.GetEntryPointPath(installDirectory);
        var temporary = $"{target}.{Guid.NewGuid():N}.partial";
        try
        {
            if (await ComponentVerifier.MatchesAsync(component, target, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var actual = await DownloadAsync(plugin, temporary, server, cancellationToken).ConfigureAwait(false);
            if (!Sha256Hash.Matches(plugin.Sha256, actual))
            {
                return new LauncherException(
                    $"{plugin.Id} is not the file the server promised, so the launcher did not use it. Try again later, or ask for help on Discord.",
                    new ComponentIntegrityException(plugin.Id, plugin.Sha256, actual));
            }

            File.Move(temporary, target, overwrite: true);
            if (!await ComponentVerifier.MatchesAsync(component, target, cancellationToken).ConfigureAwait(false))
            {
                return new LauncherException($"{plugin.Id} changed while it was being installed. {FileProblem.Antivirus}");
            }

            log.Info($"plugin {plugin.Id}: version {plugin.Version} was installed and verified");
            return null;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new LauncherException($"The download of {plugin.Id} took too long. Try again.", exception);
        }
        catch (HttpRequestException exception)
        {
            return new LauncherException($"{plugin.Id} could not be downloaded. Check your connection and try again.", exception);
        }
        catch (LauncherException exception)
        {
            return exception;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new LauncherException($"{plugin.Id} could not be installed. {FileProblem.Describe(exception)}", exception);
        }
        finally
        {
            DeleteQuietly(temporary);
        }
    }

    private async Task<string> DownloadAsync(ServerPlugin plugin, string destination, Uri? server, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        using var response = await OpenAsync(plugin, server, deadline.Token).ConfigureAwait(false);
        await using var source = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        long received = 0;
        int read;
        while ((read = await ReadFromNetworkAsync(source, buffer, deadline.Token).ConfigureAwait(false)) > 0)
        {
            received += read;
            if (received > MaxBytes)
            {
                throw new LauncherException($"{plugin.Id} is larger than a plugin may be and was rejected.");
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), deadline.Token).ConfigureAwait(false);
        }

        return Sha256Hash.Format(hash.GetHashAndReset());
    }

    private async Task<HttpResponseMessage> OpenAsync(ServerPlugin plugin, Uri? server, CancellationToken cancellationToken)
    {
        var address = plugin.DownloadUrl;
        if (!PluginSource.IsAllowed(address, server))
        {
            throw new LauncherException($"{plugin.Id} comes from a site this launcher does not trust, so it was not downloaded.");
        }

        for (var redirects = 0; ; redirects++)
        {
            var response = await httpClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))
            {
                if (response.IsSuccessStatusCode)
                {
                    return response;
                }

                response.Dispose();
                throw new LauncherException($"{plugin.Id} could not be downloaded, because the site answered with HTTP {(int)response.StatusCode}.");
            }

            var next = response.Headers.Location is { } location ? new Uri(address, location) : null;
            response.Dispose();
            if (next is null || redirects == MaxRedirects || !PluginSource.IsAllowedRedirect(address, next, server))
            {
                throw new LauncherException($"{plugin.Id} was sent on to a site this launcher does not trust, so it was not downloaded.");
            }

            address = next;
        }
    }

    private bool SetAside(string installDirectory, string id)
    {
        var path = Path.Combine(installDirectory, ServerPlugin.GetRelativePath(id));
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(paths.RemovedPlugins);
            File.Move(path, Path.Combine(paths.RemovedPlugins, $"{id}.dll.removed"), overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LauncherException($"{id} could not be removed from the game. {FileProblem.Describe(exception)}", exception);
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static async Task<int> ReadFromNetworkAsync(Stream source, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new HttpRequestException("The connection was interrupted.", exception);
        }
    }
}
