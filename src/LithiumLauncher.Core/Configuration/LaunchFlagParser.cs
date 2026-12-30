using System.Text;

namespace LithiumLauncher.Core.Configuration;

public static class LaunchFlagParser
{
    public static IReadOnlyList<string> Parse(string? text)
    {
        var flags = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var started = false;

        foreach (var character in text ?? "")
        {
            if (character == '"')
            {
                quoted = !quoted;
                started = true;
            }
            else if (char.IsWhiteSpace(character) && !quoted)
            {
                if (started)
                {
                    flags.Add(current.ToString());
                    current.Clear();
                    started = false;
                }
            }
            else if (!char.IsControl(character))
            {
                current.Append(character);
                started = true;
            }
        }

        if (quoted)
        {
            throw new LauncherException("The custom launch flags contain an unmatched quotation mark.");
        }

        if (started)
        {
            flags.Add(current.ToString());
        }

        return flags;
    }
}
