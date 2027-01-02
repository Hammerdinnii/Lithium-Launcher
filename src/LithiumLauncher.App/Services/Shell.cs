using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace LithiumLauncher.App.Services;

public interface IShell
{
    Task<string?> PickFolderAsync(string title, string? startFolder);

    Task<string?> PickSaveFileAsync(string title, string fileName);

    Task CopyTextAsync(string text);

    void OpenFolder(string path);

    void RevealFile(string path);

    void OpenLink(Uri address);

    void CloseLauncher();
}

public sealed class DesktopShell(Window window) : IShell
{
    public async Task<string?> PickFolderAsync(string title, string? startFolder)
    {
        var storage = window.StorageProvider;
        var start = startFolder is not null && Directory.Exists(startFolder)
            ? await storage.TryGetFolderFromPathAsync(startFolder)
            : null;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    public async Task<string?> PickSaveFileAsync(string title, string fileName)
    {
        var storage = window.StorageProvider;
        if (!storage.CanSave)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), fileName);
        }

        using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = fileName,
            DefaultExtension = "txt",
            FileTypeChoices = [FilePickerFileTypes.TextPlain],
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Documents)
        });
        return file?.TryGetLocalPath();
    }

    public async Task CopyTextAsync(string text)
    {
        if (window.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public void OpenFolder(string path) => Start(path);

    public void RevealFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose();
        }
        else
        {
            Start(Path.GetDirectoryName(path)!);
        }
    }

    public void OpenLink(Uri address)
    {
        if (address.Scheme == Uri.UriSchemeHttps)
        {
            Start(address.ToString());
        }
    }

    public void CloseLauncher() => window.Close();

    private static void Start(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
}
