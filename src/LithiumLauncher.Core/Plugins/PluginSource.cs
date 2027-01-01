namespace LithiumLauncher.Core.Plugins;

public static class PluginSource
{
    private const int MaxLength = 500;
    private const string GitHub = "github.com";
    private const string GitHubObjects = "objects.githubusercontent.com";
    private const string GitHubReleases = "release-assets.githubusercontent.com";

    public static Uri? Parse(string? text, Uri? server) =>
        text is { Length: > 0 and <= MaxLength } && Uri.TryCreate(text, UriKind.Absolute, out var address) && IsAllowed(address, server) ? address : null;

    public static bool IsAllowed(Uri address, Uri? server) =>
        IsPlainHttps(address) && (IsHost(address, GitHub) || IsHost(address, GitHubObjects) || (server is not null && IsHost(address, server.IdnHost)));

    public static bool IsAllowedRedirect(Uri from, Uri to, Uri? server) =>
        IsAllowed(to, server) || (IsHost(from, GitHub) && IsPlainHttps(to) && IsHost(to, GitHubReleases));

    public static bool IsAllowedForUpdate(Uri address, Uri? server) =>
        IsAllowed(address, server) || (IsPlainHttps(address) && IsHost(address, GitHubReleases));

    private static bool IsPlainHttps(Uri address) =>
        address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort && address.UserInfo.Length == 0;

    private static bool IsHost(Uri address, string host) => string.Equals(address.IdnHost, host, StringComparison.OrdinalIgnoreCase);
}
