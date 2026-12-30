using System.ComponentModel;
using LithiumLauncher.Core.Archives;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Diagnostics;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Core.Redirector;
using LithiumLauncher.Core.Steam;
using LithiumLauncher.Core.Trust;

namespace LithiumLauncher.Core.Install;

public enum InstallActivity
{
    Preparing,
    SigningIn,
    DownloadingGame,
    CheckingGame,
    AddingFiles,
    Finishing
}

public sealed record InstallProgress(
    SetupStep Step,
    SetupState State,
    string Message,
    double? Fraction = null,
    InstallActivity Activity = InstallActivity.Preparing,
    double Overall = 0);

public sealed record InstallResult(
    bool Succeeded,
    SetupStep? FailedStep,
    string Message,
    bool WasCancelled = false,
    string? GameFileProblem = null);

public sealed class InstallPipeline(
    ComponentManifest manifest,
    ComponentStore store,
    ComponentInspector components,
    SetupInspector inspector,
    DepotDownloaderRunner downloader,
    InstallPreflight preflight,
    QuarantineDetector quarantine,
    AppPaths paths,
    ILauncherLog log)
{
    private readonly InstallDetector _detector = new(manifest.Game);
    private readonly GameFileVerifier _gameFiles = new(manifest.Game);

    public async Task<InstallResult> RunAsync(
        LauncherConfig config,
        bool verifyEverything,
        ISteamInteraction steam,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var context = new Context(config, verifyEverything, steam, progress, cancellationToken);
        (SetupStep Step, Func<Context, Task<string>> Action)[] steps =
        [
            (SetupStep.GameFiles, EnsureGameFilesAsync),
            (SetupStep.BepInEx, EnsureBepInExAsync),
            (SetupStep.Redirector, EnsureRedirectorAsync),
            (SetupStep.Configuration, WriteConfigurationAsync),
            (SetupStep.Ready, ConfirmReadyAsync)
        ];

        foreach (var (step, action) in steps)
        {
            context.Step = step;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                context.Report("Checking…");
                var message = await action(context).ConfigureAwait(false);
                log.Info($"setup {step}: {message}");
                context.Complete(message);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return Cancelled(context, "Setup was cancelled.");
            }
            catch (CancelledException exception)
            {
                return Cancelled(context, exception.Message);
            }
            catch (LauncherException exception)
            {
                return Fail(context, exception.Message, exception.InnerException);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
            {
                return Fail(context, FileProblem.Describe(exception), exception);
            }
            catch (Exception exception)
            {
                return Fail(context, "Something unexpected stopped the setup. Try again. If it keeps happening, export a support bundle in Settings and ask for help on Discord.", exception);
            }
        }

        return new InstallResult(true, null, "Everything is verified. You can play.");
    }

    public async Task CleanToolSessionsAsync()
    {
        if (await FolderCleanup.TryDeleteAsync(paths.ToolSessions).ConfigureAwait(false) is not null)
        {
            log.Warn("Old temporary tool files could not be removed yet. The launcher tries again at the next start.");
        }
    }

    private InstallResult Cancelled(Context context, string message)
    {
        log.Info($"setup {context.Step}: {message}");
        context.Fail(message);
        return new InstallResult(false, context.Step, message, WasCancelled: true, context.GameFileProblem);
    }

    private InstallResult Fail(Context context, string message, Exception? cause = null)
    {
        log.Error($"setup {context.Step}: {message}", cause);
        context.Fail(message);
        return new InstallResult(false, context.Step, message, GameFileProblem: context.GameFileProblem);
    }

    private async Task<string> EnsureGameFilesAsync(Context context)
    {
        var directory = context.Config.InstallDirectory;
        if (InstallDirectoryPolicy.Validate(directory) is { } problem)
        {
            throw new LauncherException(problem);
        }

        if (!InstallDirectoryPolicy.IsSafeToPopulate(directory))
        {
            throw new LauncherException("The install folder already contains other files. Choose an empty folder.");
        }

        var install = _detector.Detect(directory);
        GameProcesses.RequireClosed(install);
        if (install.IsValid && !context.VerifyEverything)
        {
            return install.Summary;
        }

        var reason = "Sign in to Steam to download the game files you own.";
        if (install.IsValid)
        {
            context.Enter(InstallActivity.CheckingGame, 0, 0.88);
            var report = await VerifyGameFilesAsync(context, directory).ConfigureAwait(false);
            if (report is { IsIntact: true })
            {
                return $"All {report.Checked} game files match Steam's file list.";
            }

            context.GameFileProblem = Describe(report);
            reason = report is null
                ? "Steam's file list is missing, so Steam has to check the game files."
                : $"{context.GameFileProblem} Sign in to Steam to repair {(report.ProblemCount == 1 ? "it" : "them")}.";
        }

        RequireRoom(directory, downloadsGame: true);
        context.StartOver();
        await DownloadGameAsync(context, reason, validate: install.State != GameInstallState.NotInstalled).ConfigureAwait(false);

        install = _detector.Detect(directory);
        if (!install.IsValid)
        {
            throw new LauncherException($"The download finished, but the game folder is not complete. {install.Summary}");
        }

        context.Enter(InstallActivity.CheckingGame, 0.8, 0.88);
        var check = await VerifyGameFilesAsync(context, directory).ConfigureAwait(false);
        context.GameFileProblem = check is { IsIntact: true } ? null : Describe(check);
        if (check is not { IsIntact: true })
        {
            throw new LauncherException("Some downloaded game files do not match Steam's file list. Run the repair again.");
        }

        return $"Build {manifest.Game.Label} is installed. All {check.Checked} files match Steam's file list.";
    }

    private static string Describe(GameFileReport? report) => report?.ProblemCount switch
    {
        null => "The game files could not be checked.",
        1 => "1 game file is missing or damaged.",
        { } count => $"{count} game files are missing or damaged."
    };

    private Task<GameFileReport?> VerifyGameFilesAsync(Context context, string directory)
    {
        var fractions = new InlineProgress<double>(fraction => context.Report("Checking game files…", fraction));
        return _gameFiles.VerifyAsync(directory, fractions, context.CancellationToken);
    }

    private async Task DownloadGameAsync(Context context, string reason, bool validate)
    {
        var session = Path.Combine(paths.ToolSessions, Guid.NewGuid().ToString("N"));
        try
        {
            var tool = manifest.DepotDownloader;
            context.Enter(InstallActivity.Preparing, 0, 0.02);
            await using (var archive = await OpenComponentAsync(context, tool).ConfigureAwait(false))
            {
                await SafeZipExtractor.ExtractAsync(archive, session, cancellationToken: context.CancellationToken).ConfigureAwait(false);
            }

            var executable = Path.Combine(session, tool.EntryPoint);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            context.Enter(InstallActivity.SigningIn, 0.02, 0.02);
            context.Report("Waiting for Steam sign-in…");
            using var credentials = await context.Steam.RequestCredentialsAsync(reason, context.CancellationToken).ConfigureAwait(false)
                ?? throw new CancelledException("Steam sign-in was cancelled.");

            InstallReceipt.ClaimNewFolder(context.Config.InstallDirectory);
            context.Enter(InstallActivity.DownloadingGame, 0.03, 0.8);
            context.Report("Connecting to Steam…");
            var updates = new InlineProgress<DepotDownloadUpdate>(update =>
            {
                if (update.Fraction is { } fraction)
                {
                    context.Report("Downloading from Steam…", fraction);
                }
            });
            var result = await downloader.RunAsync(
                new DepotDownloadRequest(executable, context.Config.InstallDirectory, validate),
                credentials,
                context.Steam,
                updates,
                context.CancellationToken).ConfigureAwait(false);
            if (result.Problem is { } problem)
            {
                throw problem.Kind == SteamProblemKind.Cancelled
                    ? new CancelledException(problem.Message)
                    : new LauncherException(DescribeDownloadProblem(context, problem));
            }
        }
        finally
        {
            await CleanToolSessionsAsync().ConfigureAwait(false);
        }
    }

    private string DescribeDownloadProblem(Context context, SteamProblem problem) =>
        problem.Kind is SteamProblemKind.FolderAccess or SteamProblemKind.ToolStopped && preflight.IsDiskFull(context.Config.InstallDirectory)
            ? SteamProblem.For(SteamProblemKind.DiskFull).Message
            : problem.Message;

    private void RequireRoom(string directory, bool downloadsGame)
    {
        if (preflight.FindProblem(directory, downloadsGame) is { } problem)
        {
            throw new LauncherException(problem);
        }
    }

    private async Task<string> EnsureBepInExAsync(Context context)
    {
        var directory = context.Config.InstallDirectory;
        var install = _detector.Detect(directory);
        var unityLibraries = inspector.FindUnityLibraries(install, out var unityVersion)
            ?? throw new LauncherException(unityVersion is null
                ? "The game's Unity version could not be read, so BepInEx cannot be set up safely."
                : $"This launcher has no pinned checksum for the Unity {unityVersion} reference libraries, so BepInEx was not set up. Update the launcher or ask for help on Discord.");

        await EnsureArchiveAsync(context, manifest.BepInEx, 0.88, 0.93).ConfigureAwait(false);
        await EnsureArchiveAsync(context, unityLibraries, 0.93, 0.96).ConfigureAwait(false);
        await BepInExConfigFile.UpdateAsync(
            SetupInspector.GetBepInExConfigPath(directory),
            SetupInspector.OfflineUnityLibraries,
            context.CancellationToken).ConfigureAwait(false);
        return $"{manifest.BepInEx.DisplayName} {manifest.BepInEx.Version} is installed and verified.";
    }

    private async Task EnsureArchiveAsync(Context context, ComponentDescriptor component, double start, double end)
    {
        var directory = context.Config.InstallDirectory;
        var trust = await components.InspectAsync(component, directory, context.CancellationToken).ConfigureAwait(false);
        if (trust.State == TrustState.Verified)
        {
            return;
        }

        GameProcesses.RequireClosed(_detector.Detect(directory));
        RequireRoom(directory, downloadsGame: false);
        var middle = (start + end) / 2;
        context.Enter(InstallActivity.AddingFiles, start, middle);
        await using (var archive = await OpenComponentAsync(context, component).ConfigureAwait(false))
        {
            context.Enter(InstallActivity.AddingFiles, middle, end);
            var fractions = new InlineProgress<double>(fraction => context.Report($"Installing {component.DisplayName}…", fraction));
            await SafeZipExtractor
                .ExtractAsync(archive, component.GetInstallRoot(directory), fractions, cancellationToken: context.CancellationToken)
                .ConfigureAwait(false);
        }

        await RequireVerifiedAsync(component, directory, context.CancellationToken).ConfigureAwait(false);
    }

    private async Task<string> EnsureRedirectorAsync(Context context)
    {
        var component = manifest.Redirector;
        var directory = context.Config.InstallDirectory;
        var target = component.GetEntryPointPath(directory);
        if (!await ComponentVerifier.MatchesAsync(component, target, context.CancellationToken).ConfigureAwait(false))
        {
            GameProcesses.RequireClosed(_detector.Detect(directory));
            context.Enter(InstallActivity.AddingFiles, 0.96, 0.98);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temporary = target + ".tmp";
            await using (var source = await OpenComponentAsync(context, component).ConfigureAwait(false))
            await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await source.CopyToAsync(output, context.CancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, target, overwrite: true);
            await RequireVerifiedAsync(component, directory, context.CancellationToken).ConfigureAwait(false);
        }

        InstallReceipt.RecordFiles(directory, await quarantine.ListLibrariesAsync(context.CancellationToken).ConfigureAwait(false));
        return $"{component.DisplayName} {component.Version} is installed and verified.";
    }

    private async Task<string> WriteConfigurationAsync(Context context)
    {
        context.Enter(InstallActivity.Finishing, 0.98, 0.99);
        if (ServerUrlPolicy.Evaluate(context.Config.ServerUrl).IsUsable && !context.Config.Photon.IsComplete)
        {
            throw new LauncherException(SetupInspector.MultiplayerPending);
        }

        var path = Path.Combine(context.Config.InstallDirectory, manifest.Redirector.ConfigFile!);
        await RedirectorConfig.WriteAsync(path, context.Config, context.CancellationToken).ConfigureAwait(false);
        return RedirectorConfig.IsCurrent(path, context.Config)
            ? "Your LithiumRR settings were written and checked."
            : throw new LauncherException("The redirector settings could not be written correctly.");
    }

    private async Task<string> ConfirmReadyAsync(Context context)
    {
        context.Enter(InstallActivity.Finishing, 0.99, 1);
        var report = await inspector.InspectAsync(context.Config, context.CancellationToken).ConfigureAwait(false);
        return report.FirstProblem is { } problem
            ? throw new LauncherException(problem.Message)
            : "Everything is verified. You can play.";
    }

    private Task<FileStream> OpenComponentAsync(Context context, ComponentDescriptor component)
    {
        var downloads = new InlineProgress<DownloadProgress>(update =>
            context.Report($"Downloading {component.DisplayName}…", update.Fraction));
        return store.OpenAsync(component, downloads, context.CancellationToken);
    }

    private async Task RequireVerifiedAsync(ComponentDescriptor component, string directory, CancellationToken cancellationToken)
    {
        var trust = await components.InspectAsync(component, directory, cancellationToken).ConfigureAwait(false);
        if (trust.State != TrustState.Verified)
        {
            throw new LauncherException($"{component.DisplayName} did not pass verification after it was installed. Your antivirus may have changed or removed a file. Open Windows Security, then Protection history, allow the file, and try again.");
        }
    }

    private sealed class CancelledException(string message) : LauncherException(message);

    private sealed class InlineProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }

    private sealed class Context(
        LauncherConfig config,
        bool verifyEverything,
        ISteamInteraction steam,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        private (InstallActivity Activity, double Start, double End) _stage;
        private double _overall;

        public LauncherConfig Config { get; } = config;

        public bool VerifyEverything { get; } = verifyEverything;

        public ISteamInteraction Steam { get; } = steam;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public SetupStep Step { get; set; }

        public string? GameFileProblem { get; set; }

        public void Enter(InstallActivity activity, double start, double end) => _stage = (activity, start, end);

        public void StartOver() => _overall = 0;

        public void Report(string message, double? fraction = null) => Send(SetupState.Running, message, fraction);

        public void Complete(string message) => Send(SetupState.Completed, message, 1);

        public void Fail(string message) => Send(SetupState.NeedsAttention, message, null);

        private void Send(SetupState state, string message, double? fraction)
        {
            var reached = _stage.Start + ((_stage.End - _stage.Start) * Math.Clamp(fraction ?? 0, 0, 1));
            _overall = Math.Max(_overall, reached);
            progress?.Report(new InstallProgress(Step, state, message, fraction, _stage.Activity, _overall));
        }
    }
}
