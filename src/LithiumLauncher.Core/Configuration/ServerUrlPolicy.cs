namespace LithiumLauncher.Core.Configuration;

public sealed record ServerUrlEvaluation(Uri? Address, string? Error)
{
    public bool IsUsable => Address is not null;

    public bool IsMissing => Address is null && Error is null;
}

public static class ServerUrlPolicy
{
    private static readonly string[] ReservedSuffixes = [".invalid", ".example"];

    public static ServerUrlEvaluation Evaluate(string? text)
    {
        var value = (text ?? "").Trim();
        if (value.Length == 0)
        {
            return new ServerUrlEvaluation(null, null);
        }

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            value = "https://" + value;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            return Reject("Enter a server address such as https://play.your-server.com.");
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            return Reject("The server address must start with https:// because the game always connects that way.");
        }

        if (uri.UserInfo.Length > 0)
        {
            return Reject("Remove the user name or password from the server address.");
        }

        if (!uri.IsDefaultPort)
        {
            return Reject("Remove the port number. The game always connects on the standard https port, 443.");
        }

        if (uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            return Reject("Enter only the host name, without anything after it. The game ignores the rest of the address.");
        }

        if (ReservedSuffixes.Any(suffix => uri.IdnHost.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            return Reject("That is a placeholder address. Enter your real server address.");
        }

        if (uri.IdnHost.Equals("rec.net", StringComparison.OrdinalIgnoreCase)
            || uri.IdnHost.EndsWith(".rec.net", StringComparison.OrdinalIgnoreCase))
        {
            return Reject("That is the original Rec Room service, which this launcher does not connect to.");
        }

        var host = uri.HostNameType == UriHostNameType.IPv6 ? $"[{uri.IdnHost}]" : uri.IdnHost;
        return new ServerUrlEvaluation(new Uri($"https://{host}/"), null);
    }

    public static string ToOrigin(Uri address) => address.GetLeftPart(UriPartial.Authority);

    private static ServerUrlEvaluation Reject(string message) => new(null, message);
}
