using System.Text;
using System.Text.RegularExpressions;

namespace LithiumLauncher.Core.Game;

public static partial class UnityVersionReader
{
    private static readonly (string File, int[] Offsets)[] Sources =
    [
        ("globalgamemanagers", [0x14, 0x30]),
        ("data.unity3d", [0x12])
    ];

    public static string? Read(string executablePath)
    {
        var dataFolder = Path.Combine(
            Path.GetDirectoryName(executablePath)!,
            Path.GetFileNameWithoutExtension(executablePath) + "_Data");
        foreach (var (file, offsets) in Sources)
        {
            var path = Path.Combine(dataFolder, file);
            if (!File.Exists(path))
            {
                continue;
            }

            var header = new byte[128];
            using var stream = File.OpenRead(path);
            var length = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            foreach (var offset in offsets.Where(offset => offset < length))
            {
                var match = VersionText().Match(Encoding.ASCII.GetString(header, offset, length - offset));
                if (match.Success)
                {
                    return match.Groups["version"].Value;
                }
            }
        }

        return null;
    }

    [GeneratedRegex(@"^(?<version>\d{1,4}\.\d{1,2}\.\d{1,3})[abfpx]\d+", RegexOptions.CultureInvariant)]
    private static partial Regex VersionText();
}
