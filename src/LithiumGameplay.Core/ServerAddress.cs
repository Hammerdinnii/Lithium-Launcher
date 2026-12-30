namespace LithiumGameplay;

public static class ServerAddress
{
    public static Uri? Find(string redirectorSettings)
    {
        var section = "";
        foreach (var line in redirectorSettings.Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
            }
            else if (section == "Server" && line.IndexOf('=') is > 0 and var split && line[..split].Trim() == "RecNet NameServer Host")
            {
                return Parse(line[(split + 1)..].Trim());
            }
        }

        return null;
    }

    private static Uri? Parse(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps && address.Host.Length > 0 && address.UserInfo.Length == 0
            ? new Uri(address.GetLeftPart(UriPartial.Authority) + "/")
            : null;
}
