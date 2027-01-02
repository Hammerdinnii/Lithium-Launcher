using System.Globalization;
using System.Text.Json;

namespace LithiumGameplay;

public sealed record PersonalBest(TimeSpan Time, string? SetOn);

public sealed class PersonalBests
{
    public const string FileName = "splits.json";

    private const int Version = 1;
    private const int MaxFileBytes = 256 * 1024;
    private const int MaxIdLength = 64;

    private static readonly TimeSpan LongestRun = TimeSpan.FromHours(24);

    private readonly string? _path;
    private readonly Func<DateTimeOffset> _now;
    private readonly SortedDictionary<string, PersonalBest> _bests = new(StringComparer.Ordinal);
    private bool _isDamaged;

    public PersonalBests(string? path, Func<DateTimeOffset>? now = null)
    {
        _path = path;
        _now = now ?? (() => DateTimeOffset.Now);
        Load();
    }

    public static string? DefaultPath
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return local.Length == 0 ? null : Path.Combine(local, "LithiumRR", FileName);
        }
    }

    public int Count => _bests.Count;

    public PersonalBest? Find(string activity) => _bests.TryGetValue(activity, out var best) ? best : null;

    public static bool IsBetter(TimeSpan time, TimeSpan? best) => time > TimeSpan.Zero && time < LongestRun && (best is null || time < best);

    public bool Set(string activity, TimeSpan time) => Put(activity, new PersonalBest(time, _now().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    public bool Put(string activity, PersonalBest? best)
    {
        if (best is not null)
        {
            _bests[activity] = best;
        }
        else
        {
            _bests.Remove(activity);
        }

        return Save();
    }

    private void Load()
    {
        try
        {
            if (_path is null || !File.Exists(_path))
            {
                return;
            }

            _isDamaged = true;
            if (new FileInfo(_path).Length > MaxFileBytes)
            {
                return;
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(_path));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("personalBests", out var list)
                || list.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            _isDamaged = false;
            foreach (var item in list.EnumerateObject())
            {
                if (Read(item) is { } best)
                {
                    _bests[item.Name] = best;
                }
                else
                {
                    _isDamaged = true;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
        }
    }

    private static PersonalBest? Read(JsonProperty item)
    {
        if (item.Name.Length is 0 or > MaxIdLength
            || item.Value.ValueKind != JsonValueKind.Object
            || !item.Value.TryGetProperty("milliseconds", out var number)
            || number.ValueKind != JsonValueKind.Number
            || !number.TryGetInt64(out var milliseconds)
            || milliseconds <= 0
            || milliseconds >= LongestRun.TotalMilliseconds)
        {
            return null;
        }

        var setOn = item.Value.TryGetProperty("setOn", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
        return new PersonalBest(
            TimeSpan.FromMilliseconds(milliseconds),
            DateTime.TryParseExact(setOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? setOn : null);
    }

    private bool Save()
    {
        if (_path is null)
        {
            return false;
        }

        var temporary = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(temporary, Write());
            if (_isDamaged && File.Exists(_path))
            {
                File.Copy(_path, _path + ".bad", overwrite: true);
                _isDamaged = false;
            }

            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Discard(temporary);
            return false;
        }
    }

    private static void Discard(string temporary)
    {
        try
        {
            File.Delete(temporary);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private byte[] Write()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            writer.WriteStartObject("personalBests");
            foreach (var (activity, best) in _bests)
            {
                writer.WriteStartObject(activity);
                writer.WriteNumber("milliseconds", (long)best.Time.TotalMilliseconds);
                if (best.SetOn is not null)
                {
                    writer.WriteString("setOn", best.SetOn);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }
}
