using System.Text;

namespace LithiumLauncher.Core.Launch;

public sealed class LogFollower(string path, DateTime? ignoreBefore = null)
{
    private const int ChunkBytes = 1024 * 1024;

    private readonly StringBuilder _pending = new();
    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private long _position;

    public IReadOnlyList<string> ReadNewLines(bool gameHasClosed)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (ignoreBefore is { } start && File.GetLastWriteTimeUtc(stream.SafeFileHandle) < start)
            {
                return [];
            }

            if (stream.Length < _position)
            {
                _position = 0;
                _pending.Clear();
                _decoder.Reset();
            }

            var added = stream.Length - _position;
            if (added > 0)
            {
                Append(stream, (int)Math.Min(added, ChunkBytes));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var parts = _pending.ToString().Split('\n');
        _pending.Clear();
        var lines = parts[..^1].Select(line => line.TrimEnd('\r')).ToList();
        if (gameHasClosed)
        {
            lines.Add(parts[^1]);
        }
        else
        {
            _pending.Append(parts[^1]);
        }

        return lines;
    }

    private void Append(FileStream stream, int bufferSize)
    {
        var bytes = new byte[bufferSize];
        var text = new char[bufferSize + 1];
        stream.Seek(_position, SeekOrigin.Begin);
        while (stream.Read(bytes) is > 0 and var read)
        {
            _position += read;
            _pending.Append(text, 0, _decoder.GetChars(bytes.AsSpan(0, read), text, flush: false));
        }
    }
}
