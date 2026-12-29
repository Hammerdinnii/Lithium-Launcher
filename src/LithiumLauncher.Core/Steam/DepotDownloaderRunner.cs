using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Diagnostics;

namespace LithiumLauncher.Core.Steam;

public sealed record DepotDownloadRequest(string ExecutablePath, string InstallDirectory, bool ValidateExistingFiles);

public sealed record DepotDownloadUpdate(double? Fraction, string? Line);

public sealed record DepotDownloadResult(SteamProblem? Problem, bool TokenLeftoversRemain)
{
    public bool Succeeded => Problem is null;
}

public sealed class DepotDownloaderRunner(GameTarget target, AppPaths paths, ILauncherLog log, string? tokenStorageRoot = null)
{
    private readonly string _tokenStorageRoot = tokenStorageRoot ?? SteamTokenGuard.DefaultStorageRoot;

    public bool RecoverInterruptedSession() => SteamTokenGuard.Recover(_tokenStorageRoot, paths.TokenJournal);

    public async Task<DepotDownloadResult> RunAsync(
        DepotDownloadRequest request,
        SteamCredentials credentials,
        ISteamInteraction interaction,
        IProgress<DepotDownloadUpdate>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var guard = SteamTokenGuard.Begin(_tokenStorageRoot, paths.TokenJournal);
        SteamProblem? problem;
        try
        {
            var typesCode = false;
            while (true)
            {
                using var session = new Session(credentials, interaction, progress, log);
                problem = await session.RunAsync(BuildStartInfo(request, credentials, typesCode), cancellationToken).ConfigureAwait(false);
                if (typesCode || !session.CodeWanted)
                {
                    break;
                }

                typesCode = true;
            }
        }
        finally
        {
            await guard.DisposeAsync().ConfigureAwait(false);
            if (guard.LeftoversRemain)
            {
                log.Warn("A temporary Steam sign-in file could not be removed yet. Cleanup will run again at the next start.");
            }
        }

        return new DepotDownloadResult(problem, guard.LeftoversRemain);
    }

    internal ProcessStartInfo BuildStartInfo(DepotDownloadRequest request, SteamCredentials credentials, bool typesCode = false)
    {
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var start = new ProcessStartInfo(request.ExecutablePath)
        {
            WorkingDirectory = Path.GetDirectoryName(request.ExecutablePath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = encoding,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding
        };

        foreach (var argument in new[]
        {
            "-app", target.AppId.ToString(CultureInfo.InvariantCulture),
            "-depot", target.DepotId.ToString(CultureInfo.InvariantCulture),
            "-manifest", target.ManifestId,
            "-dir", request.InstallDirectory,
            "-username", credentials.Username
        })
        {
            start.ArgumentList.Add(argument);
        }

        if (request.ValidateExistingFiles)
        {
            start.ArgumentList.Add("-validate");
        }

        if (typesCode)
        {
            start.ArgumentList.Add("-no-mobile");
        }

        return start;
    }

    private sealed class Session(
        SteamCredentials credentials,
        ISteamInteraction interaction,
        IProgress<DepotDownloadUpdate>? progress,
        ILauncherLog log) : IDisposable
    {
        private readonly SemaphoreSlim _promptGate = new(1, 1);
        private readonly CancellationTokenSource _abort = new();
        private readonly List<string> _sessionSecrets = [credentials.Username];
        private readonly object _problemGate = new();
        private readonly object _mobileGate = new();
        private volatile SteamProblem? _problem;
        private volatile bool _codeRejected;
        private bool _passwordSent;
        private volatile bool _mobileWaiting;
        private volatile bool _codeWanted;

        public bool CodeWanted => _codeWanted;

        public async Task<SteamProblem?> RunAsync(ProcessStartInfo start, CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _abort.Token);
            using var job = OperatingSystem.IsWindows() ? new ProcessLifetimeJob() : null;
            using var process = new Process { StartInfo = start };
            try
            {
                process.Start();
            }
            catch (Win32Exception exception)
            {
                log.Error("steam: the download tool could not be started", exception);
                return SteamProblem.FromStartError(exception.NativeErrorCode);
            }

            using var stop = linked.Token.Register(() => Stop(process));
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    Attach(job!, process);
                }

                await Task.WhenAll(
                    Pump(process.StandardOutput, process.StandardInput, linked.Token),
                    Pump(process.StandardError, process.StandardInput, linked.Token)).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
                await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_abort.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                return _problem ?? SteamProblem.For(SteamProblemKind.Cancelled);
            }
            finally
            {
                await StopAsync(process).ConfigureAwait(false);
                SetMobileWaiting(false);
            }

            if (process.ExitCode == 0)
            {
                return _problem is { StopsAFinishedDownload: true } ? _problem : null;
            }

            var stopped = SteamProblem.FromExitCode(process.ExitCode);
            return stopped.Outranks(_problem) ? stopped : _problem;
        }

        public void Dispose()
        {
            _promptGate.Dispose();
            _abort.Dispose();
        }

        [SupportedOSPlatform("windows")]
        private void Attach(ProcessLifetimeJob job, Process process)
        {
            try
            {
                job.Attach(process);
            }
            catch (Win32Exception exception)
            {
                log.Warn($"steam: the download tool closed too early to be watched (code {exception.NativeErrorCode})");
            }
        }

        private Task Pump(TextReader reader, TextWriter input, CancellationToken cancellationToken) =>
            DepotDownloaderOutput.PumpAsync(
                reader,
                line =>
                {
                    HandleLine(line);
                    return Task.CompletedTask;
                },
                pending => HandlePendingAsync(pending, input, cancellationToken),
                cancellationToken);

        private void HandleLine(string line)
        {
            if (DepotDownloaderOutput.IsRejectedCode(line))
            {
                _codeRejected = true;
            }

            if (DepotDownloaderOutput.IsMobileConfirmation(line))
            {
                SetMobileWaiting(true);
            }
            else if (_mobileWaiting && !DepotDownloaderOutput.IsBeforeApproval(line))
            {
                SetMobileWaiting(false);
            }

            var fraction = DepotDownloaderOutput.MatchProgress(line);
            Note(fraction is null ? SteamProblem.FromLine(line) : null);
            var safe = Sanitize(line);
            progress?.Report(new DepotDownloadUpdate(fraction, safe));
            if (fraction is null && !DepotDownloaderOutput.IsFileNotice(line))
            {
                log.Info("steam: " + safe);
            }
        }

        private void Note(SteamProblem? problem)
        {
            lock (_problemGate)
            {
                if (problem?.Outranks(_problem) == true)
                {
                    _problem = problem;
                }
            }
        }

        private async Task<bool> HandlePendingAsync(string pending, TextWriter input, CancellationToken cancellationToken)
        {
            var prompt = DepotDownloaderOutput.MatchPrompt(pending, out var emailHint);
            if (prompt == DepotPrompt.None)
            {
                return false;
            }

            await _promptGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (prompt == DepotPrompt.Password)
                {
                    await AnswerPasswordAsync(input).ConfigureAwait(false);
                }
                else
                {
                    await AnswerCodeAsync(prompt, emailHint, input, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (IOException)
            {
                log.Warn("steam: the download tool closed before it read the answer");
            }
            finally
            {
                _promptGate.Release();
            }

            return true;
        }

        private async Task AnswerPasswordAsync(TextWriter input)
        {
            if (_passwordSent)
            {
                Abort(SteamProblemKind.WrongPassword);
            }

            _passwordSent = true;
            await credentials.WritePasswordAsync(input).ConfigureAwait(false);
        }

        private async Task AnswerCodeAsync(DepotPrompt prompt, string? emailHint, TextWriter input, CancellationToken cancellationToken)
        {
            var method = prompt == DepotPrompt.EmailCode ? SteamGuardMethod.Email : SteamGuardMethod.AuthenticatorApp;
            var challenge = new SteamGuardChallenge(method, emailHint, _codeRejected);
            _codeRejected = false;
            var code = (await interaction.RequestGuardCodeAsync(challenge, cancellationToken).ConfigureAwait(false))?.Trim();
            if (string.IsNullOrEmpty(code) || code.Any(character => !char.IsAsciiLetterOrDigit(character)))
            {
                Abort(SteamProblemKind.Cancelled);
            }

            lock (_sessionSecrets)
            {
                _sessionSecrets.Add(code!);
            }

            await input.WriteAsync(code + "\n").ConfigureAwait(false);
            await input.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private string Sanitize(string line)
        {
            if (credentials.PasswordAppearsIn(line))
            {
                return "[line withheld]";
            }

            lock (_sessionSecrets)
            {
                foreach (var secret in _sessionSecrets)
                {
                    if (secret.Length > 0)
                    {
                        line = line.Replace(secret, "[STEAM-ACCOUNT]", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }

            return line;
        }

        private void SetMobileWaiting(bool waiting)
        {
            lock (_mobileGate)
            {
                if (_mobileWaiting != waiting)
                {
                    _mobileWaiting = waiting;
                    interaction.NotifyMobileConfirmation(waiting ? new SteamMobileWait(UseCode, CancelMobileWait) : null);
                }
            }
        }

        private void UseCode() => LeaveMobileWait(() => _codeWanted = true);

        private void CancelMobileWait() => LeaveMobileWait(() => Note(SteamProblem.For(SteamProblemKind.Cancelled)));

        private void LeaveMobileWait(Action decide)
        {
            lock (_mobileGate)
            {
                if (_mobileWaiting && !_abort.IsCancellationRequested)
                {
                    decide();
                    _ = _abort.CancelAsync();
                }
            }
        }

        private void Abort(SteamProblemKind kind)
        {
            Note(SteamProblem.For(kind));
            _abort.Cancel();
            _abort.Token.ThrowIfCancellationRequested();
        }

        private static async Task StopAsync(Process process)
        {
            Stop(process);
            await process.WaitForExitAsync().ConfigureAwait(false);
        }

        private static void Stop(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or AggregateException)
            {
            }
        }
    }
}
