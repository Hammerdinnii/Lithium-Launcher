using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Configuration;
using LithiumLauncher.Core.Game;
using LithiumLauncher.Core.Redirector;
using LithiumLauncher.Core.Trust;

namespace LithiumLauncher.Core.Install;

public enum SetupStep
{
    GameFiles,
    BepInEx,
    Redirector,
    Configuration,
    Ready
}

public enum SetupState
{
    Pending,
    Running,
    NeedsAttention,
    Completed
}

public sealed record SetupStepStatus(SetupStep Step, SetupState State, string Message);

public sealed record SetupReport(
    GameInstall Install,
    IReadOnlyList<SetupStepStatus> Steps,
    QuarantineReport? Quarantine = null,
    string? GameFileProblem = null)
{
    public bool IsReady => Steps.All(step => step.State == SetupState.Completed);

    public bool IsInstalled => Steps
        .Where(step => step.Step is SetupStep.GameFiles or SetupStep.BepInEx or SetupStep.Redirector)
        .All(step => step.State == SetupState.Completed);

    public SetupStepStatus Get(SetupStep step) => Steps.First(item => item.Step == step);

    public SetupStepStatus? FirstProblem => Steps.FirstOrDefault(step => step.State != SetupState.Completed);
}

public sealed class SetupInspector(ComponentManifest manifest, ComponentInspector components, QuarantineDetector quarantine)
{
    public const string MultiplayerPending = "Multiplayer setup in progress on server.";
    public const string ServerMissing = "This launcher has no server address yet. Add one in Settings, under Advanced.";

    private readonly InstallDetector _detector = new(manifest.Game);

    public async Task<SetupReport> InspectAsync(LauncherConfig config, CancellationToken cancellationToken = default)
    {
        var directory = config.InstallDirectory;
        var install = _detector.Detect(directory);
        var steps = new List<SetupStepStatus>
        {
            new(SetupStep.GameFiles, install.State switch
            {
                GameInstallState.Valid => SetupState.Completed,
                GameInstallState.NotInstalled => SetupState.Pending,
                _ => SetupState.NeedsAttention
            }, install.Summary),
            await InspectBepInExAsync(install, directory, cancellationToken).ConfigureAwait(false),
            Describe(
                SetupStep.Redirector,
                await components.InspectAsync(manifest.Redirector, directory, cancellationToken).ConfigureAwait(false)),
            InspectConfiguration(config, directory)
        };

        var needsFiles = install.IsValid
            && steps.Any(step => step.Step is SetupStep.BepInEx or SetupStep.Redirector && step.State != SetupState.Completed);
        var missing = needsFiles ? await quarantine.DetectAsync(directory, cancellationToken).ConfigureAwait(false) : null;
        if (missing is not null)
        {
            ExplainMissingFiles(steps, missing);
        }

        var blocker = steps.FirstOrDefault(step => step.State != SetupState.Completed);
        steps.Add(blocker is null
            ? new SetupStepStatus(SetupStep.Ready, SetupState.Completed, "Everything is verified. You can play.")
            : new SetupStepStatus(SetupStep.Ready, SetupState.Pending, "Finish the steps above first."));
        var damage = install.IsValid ? InstallReceipt.Read(directory)?.GameFileProblem : null;
        return new SetupReport(install, steps, missing, damage);
    }

    public ComponentDescriptor? FindUnityLibraries(GameInstall install, out string? unityVersion)
    {
        unityVersion = install.ExecutablePath is null ? null : UnityVersionReader.Read(install.ExecutablePath);
        return unityVersion is null ? null : manifest.UnityLibraries.Find(unityVersion);
    }

    public static string GetBepInExConfigPath(string installDirectory) => Path.Combine(installDirectory, "BepInEx", "config", "BepInEx.cfg");

    public static IReadOnlyList<BepInExSetting> OfflineUnityLibraries { get; } = [new("IL2CPP", "UnityBaseLibrariesSource", "")];

    private async Task<SetupStepStatus> InspectBepInExAsync(GameInstall install, string directory, CancellationToken cancellationToken)
    {
        var bepInEx = Describe(
            SetupStep.BepInEx,
            await components.InspectAsync(manifest.BepInEx, directory, cancellationToken).ConfigureAwait(false));
        if (bepInEx.State != SetupState.Completed)
        {
            return bepInEx;
        }

        if (FindUnityLibraries(install, out _) is not { } unityLibraries)
        {
            return new SetupStepStatus(SetupStep.BepInEx, SetupState.NeedsAttention, "The Unity reference libraries are not set up yet.");
        }

        var unity = Describe(
            SetupStep.BepInEx,
            await components.InspectAsync(unityLibraries, directory, cancellationToken).ConfigureAwait(false));
        if (unity.State != SetupState.Completed)
        {
            return unity;
        }

        return BepInExConfigFile.Contains(GetBepInExConfigPath(directory), OfflineUnityLibraries)
            ? bepInEx
            : new SetupStepStatus(SetupStep.BepInEx, SetupState.NeedsAttention, "BepInEx is still set to download files by itself.");
    }

    private void ExplainMissingFiles(List<SetupStepStatus> steps, QuarantineReport missing)
    {
        foreach (var group in missing.Files.GroupBy(file => file == manifest.Redirector.EntryPoint ? SetupStep.Redirector : SetupStep.BepInEx))
        {
            var index = steps.FindIndex(step => step.Step == group.Key);
            if (steps[index].State != SetupState.Completed)
            {
                steps[index] = new SetupStepStatus(group.Key, SetupState.NeedsAttention, new QuarantineReport([.. group]).ShortDetail);
            }
        }
    }

    private SetupStepStatus InspectConfiguration(LauncherConfig config, string directory)
    {
        var evaluation = ServerUrlPolicy.Evaluate(config.ServerUrl);
        if (!evaluation.IsUsable)
        {
            return new SetupStepStatus(
                SetupStep.Configuration,
                SetupState.NeedsAttention,
                evaluation.Error ?? ServerMissing);
        }

        if (!config.Photon.IsComplete)
        {
            return new SetupStepStatus(SetupStep.Configuration, SetupState.NeedsAttention, MultiplayerPending);
        }

        return RedirectorConfig.IsCurrent(Path.Combine(directory, manifest.Redirector.ConfigFile!), config)
            ? new SetupStepStatus(SetupStep.Configuration, SetupState.Completed, $"Connected to {evaluation.Address!.Host}.")
            : new SetupStepStatus(SetupStep.Configuration, SetupState.Pending, "Your settings have not been written yet.");
    }

    private static SetupStepStatus Describe(SetupStep step, ComponentTrust trust)
    {
        var name = trust.Component.DisplayName;
        return trust.State switch
        {
            TrustState.Verified => new SetupStepStatus(step, SetupState.Completed, $"{name} {trust.Component.Version} is installed and verified."),
            TrustState.Modified => new SetupStepStatus(step, SetupState.NeedsAttention, $"{name} has changed files and needs a repair."),
            TrustState.CannotVerify => new SetupStepStatus(step, SetupState.NeedsAttention, $"{name} could not be verified. Run a repair."),
            _ => new SetupStepStatus(step, SetupState.Pending, $"{name} is not installed yet.")
        };
    }
}
