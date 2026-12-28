using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LithiumLauncher.Core.Configuration;

public sealed class DismissedNotices(AppPaths paths)
{
    private const int Keep = 20;
    private const int MaxBytes = 64 * 1024;

    private readonly List<string> _known = Load(paths.DismissedNotices);

    public bool Contains(string notice) => _known.Contains(Hash(notice));

    public void Add(string notice)
    {
        var hash = Hash(notice);
        _known.Remove(hash);
        _known.Add(hash);
        if (_known.Count > Keep)
        {
            _known.RemoveRange(0, _known.Count - Keep);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(paths.DismissedNotices)!);
            var temporary = paths.DismissedNotices + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_known));
            File.Move(temporary, paths.DismissedNotices, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string Hash(string notice) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(notice)));

    private static List<string> Load(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: <= MaxBytes }
                ? (JsonSerializer.Deserialize<List<string?>>(File.ReadAllText(path)) ?? []).OfType<string>().TakeLast(Keep).ToList()
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
