using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;
using LithiumLauncher.Core.Components;
using LithiumLauncher.Core.Install;
using LithiumLauncher.Core.Plugins;
using LithiumLauncher.Core.Trust;

namespace LithiumLauncher.App.ViewModels;

public sealed class ComponentTrustViewModel(ComponentTrust trust, IShell shell)
{
    public string Name => trust.Component.DisplayName;

    public string Version => trust.Component.Version;

    public string PinnedSha256 => trust.Component.Sha256;

    public string Source => trust.Component.Url.Host;

    public bool IsVerified => trust.State == TrustState.Verified;

    public bool IsProblem => trust.State is TrustState.Modified or TrustState.CannotVerify;

    private bool IsPlugin => trust.Component.EntryPoint.StartsWith(ServerPlugin.Folder, StringComparison.Ordinal) && trust.Component.Id != ComponentManifest.RedirectorId;

    public string StateLabel => trust.State switch
    {
        TrustState.Verified => "Verified",
        TrustState.Modified => "Modified",
        TrustState.CannotVerify => "Cannot verify",
        _ when trust.Component.Id == ComponentManifest.DepotDownloaderId => "Checked on use",
        _ => "Not installed"
    };

    public string Detail => trust.State switch
    {
        TrustState.Verified when trust.FilesChecked > 1 => $"All {trust.FilesChecked} installed files match the pinned archive.",
        TrustState.Verified => "The installed file matches this checksum exactly.",
        TrustState.Modified when IsPlugin => "The installed file has a different checksum. It is replaced the next time you click Play.",
        TrustState.Modified when trust.Component.Kind == ComponentKind.File => $"The installed file has a different checksum: {trust.InstalledSha256}",
        TrustState.Modified => $"{trust.Problems.Count} of {trust.FilesChecked} files differ from the pinned archive. Run Verify & Repair.",
        TrustState.CannotVerify => "The pinned archive is not available to compare against. Run Verify & Repair.",
        _ when trust.Component.Id == ComponentManifest.DepotDownloaderId => "Checked before each use, then removed. It is never kept installed.",
        _ when IsPlugin => "This add-on is downloaded and checked the next time you click Play.",
        _ => "This checksum is enforced when setup downloads the file."
    };

    public IAsyncRelayCommand CopyCommand { get; } = new AsyncRelayCommand(() => shell.CopyTextAsync(trust.Component.Sha256));
}

public sealed partial class TrustViewModel(AppServices services, IShell shell) : ObservableObject
{
    [ObservableProperty]
    private string _launcherSha256 = "Calculating…";

    [ObservableProperty]
    private string? _unexpectedLibraries;

    public ObservableCollection<ComponentTrustViewModel> Components { get; } = [];

    public bool IsPublicRelease => services.IsPublicRelease;

    public string Introduction => IsPublicRelease
        ? "Check for yourself that this launcher came from the public source code, and that nothing it installed has been changed."
        : "Check for yourself that nothing this launcher installed has been changed.";

    public string HashAdvice => IsPublicRelease
        ? "It should match SHA256SUMS.txt on the GitHub release page."
        : "Compare it with the SHA-256 you were given with this file.";

    public string AttestationCommand => $"gh attestation verify {BuildInfo.ReleaseAssetName} --repo {BuildInfo.RepositorySlug}";

    public string ReleaseName => IsPublicRelease
        ? $"{BuildInfo.ReleaseAssetName}, version {BuildInfo.Version}"
        : $"LithiumRR Launcher, private test build {BuildInfo.Version}";

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            var directory = services.Config.InstallDirectory;
            var (reports, unexpected) = await Task.Run(() => InspectAsync(directory));
            Components.Clear();
            foreach (var report in reports)
            {
                Components.Add(new ComponentTrustViewModel(report, shell));
            }

            UnexpectedLibraries = unexpected.Count == 0
                ? null
                : $"{unexpected.Count} extra {(unexpected.Count == 1 ? "file was" : "files were")} not installed by this launcher: {string.Join(", ", unexpected.Take(5))}";
            if (Environment.ProcessPath is { } executable)
            {
                LauncherSha256 = await Task.Run(() => Sha256Hash.ComputeFileAsync(executable));
            }
        }
        catch (Exception exception) when (exception is LauncherException or IOException or UnauthorizedAccessException)
        {
            services.Log.Error("trust check failed", exception);
            LauncherSha256 = "This could not be calculated.";
        }
    }

    [RelayCommand]
    private Task CopyLauncherHashAsync() => shell.CopyTextAsync(LauncherSha256);

    [RelayCommand]
    private Task CopyCommandAsync() => shell.CopyTextAsync(AttestationCommand);

    [RelayCommand]
    private void OpenRepository() => shell.OpenLink(new Uri(BuildInfo.RepositoryUrl));

    private async Task<(IReadOnlyList<ComponentTrust> Reports, IReadOnlyList<string> Unexpected)> InspectAsync(string directory)
    {
        var manifest = services.Manifest;
        var reports = new List<ComponentTrust>
        {
            await services.Components.InspectAsync(manifest.Redirector, directory),
            await services.Components.InspectAsync(manifest.BepInEx, directory),
            await services.Components.InspectAsync(manifest.DepotDownloader, directory)
        };
        var install = new Core.Game.InstallDetector(manifest.Game).Detect(directory);
        if (services.Setup.FindUnityLibraries(install, out _) is { } unity)
        {
            reports.Insert(2, await services.Components.InspectAsync(unity, directory));
        }

        var plugins = services.Plugins.GetWanted(services.Config.OptionalPlugins).ToArray();
        foreach (var plugin in plugins)
        {
            reports.Add(await services.Components.InspectAsync(plugin.ToComponent(), directory));
        }

        var known = plugins.Select(plugin => plugin.RelativePath);
        return (reports, await services.Components.FindUnexpectedLibrariesAsync(manifest, directory, known));
    }
}
