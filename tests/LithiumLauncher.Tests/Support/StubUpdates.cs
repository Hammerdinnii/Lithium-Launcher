using LithiumLauncher.Core.Updates;

namespace LithiumLauncher.Tests.Support;

public sealed class StubUpdateProcess : IUpdateProcess
{
    public int? ExitCode { get; set; }

    public bool WasKilled { get; private set; }

    public void Kill() => WasKilled = true;

    public void Dispose()
    {
    }
}

public sealed class StubUpdateProcesses : IUpdateProcesses
{
    public List<(string Path, string[] Arguments)> Started { get; } = [];

    public Action<string, StubUpdateProcess>? OnStart { get; set; }

    public StubUpdateProcess? Last { get; private set; }

    public bool LauncherCloses { get; set; } = true;

    public IUpdateProcess Start(string path, IReadOnlyList<string> arguments)
    {
        Started.Add((path, [.. arguments]));
        Last = new StubUpdateProcess();
        OnStart?.Invoke(path, Last);
        return Last;
    }

    public Task<bool> WaitForExitAsync(int processId, TimeSpan timeout) => Task.FromResult(LauncherCloses);
}

public static class TestPrograms
{
    public static byte[] Create(string marker, int padding = 0)
    {
        var header = new byte[68];
        "MZ"u8.CopyTo(header);
        BitConverter.GetBytes(64).CopyTo(header, 60);
        "PE\0\0"u8.CopyTo(header.AsSpan(64));
        return [.. header, .. System.Text.Encoding.UTF8.GetBytes(marker), .. new byte[padding]];
    }

    public static string Write(string path, string marker)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Create(marker));
        return path;
    }
}

public sealed class TestRelease(StubHttpHandler http, string version = "1.3.0")
{
    public const string AssetName = "LithiumRR-Launcher-win-x64.exe";

    private const string Repository = "Hammerdinnii/Lithium-Launcher";

    public string ApiUrl => $"https://api.github.com/repos/{Repository}/releases/tags/v{version}";

    public string DownloadUrl => GetUrl(AssetName);

    public string StorageUrl => $"https://release-assets.githubusercontent.com/production/{version}/1?sp=r&sig=abc%2B";

    public byte[] Program { get; } = TestPrograms.Create($"launcher {version}", padding: 300_000);

    public string GetUrl(string name) => $"https://github.com/{Repository}/releases/download/v{version}/{name}";

    public TestRelease Publish(string? checksums = null, byte[]? served = null, string checksumsName = "SHA256SUMS.txt", string assetName = AssetName)
    {
        PublishAssets((assetName, Program.Length), (checksumsName, 97), ("LithiumGameplay.dll", 5));
        http.Redirect(GetUrl(assetName), StorageUrl).Bytes(StorageUrl, served ?? Program);
        http.Bytes(GetUrl(checksumsName), System.Text.Encoding.UTF8.GetBytes(checksums ?? $"{TestArchives.Sha256(Program)}  {assetName}\n"));
        return this;
    }

    public TestRelease PublishAssets(params (string Name, long Size)[] assets)
    {
        var entries = assets.Select(asset => $$"""{"name":"{{asset.Name}}","size":{{asset.Size}},"browser_download_url":"{{GetUrl(asset.Name)}}"}""");
        http.Json(ApiUrl, $$"""{"tag_name":"v{{version}}","draft":false,"body":"Notes","assets":[{{string.Join(',', entries)}}]}""");
        return this;
    }
}
