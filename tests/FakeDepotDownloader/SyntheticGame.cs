using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace FakeDepotDownloader;

public static class SyntheticGame
{
    public const uint DepotId = 471711;
    public const ulong ManifestId = 6426603215211043630;
    public const string UnityVersion = "2021.3.99";
    public const string ExecutableName = "SyntheticGame.exe";

    public static IReadOnlyDictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>
    {
        [ExecutableName] = Encoding.UTF8.GetBytes("synthetic executable"),
        ["GameAssembly.dll"] = Encoding.UTF8.GetBytes("synthetic library"),
        ["SyntheticGame_Data/globalgamemanagers"] = [.. new byte[0x30], .. Encoding.ASCII.GetBytes(UnityVersion + "f1\0"), .. new byte[16]],
        ["SyntheticGame_Data/level0"] = Encoding.UTF8.GetBytes("synthetic level")
    };

    public static void Write(string directory, ulong installedManifest = ManifestId)
    {
        foreach (var (name, content) in Files)
        {
            var path = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
        }

        var metadata = Path.Combine(directory, ".DepotDownloader");
        Directory.CreateDirectory(metadata);
        var manifest = BuildManifest(Files);
        var manifestPath = Path.Combine(metadata, $"{DepotId}_{ManifestId}.manifest");
        File.WriteAllBytes(manifestPath, manifest);
        File.WriteAllBytes(manifestPath + ".sha", SHA1.HashData(manifest));
        WriteDepotConfig(directory, installedManifest);
    }

    public static void WriteDepotConfig(string directory, ulong installedManifest)
    {
        var metadata = Path.Combine(directory, ".DepotDownloader");
        Directory.CreateDirectory(metadata);
        using var entry = new MemoryStream();
        WriteNumber(entry, 1, DepotId);
        WriteNumber(entry, 2, installedManifest);
        using var file = File.Create(Path.Combine(metadata, "depot.config"));
        using var deflate = new DeflateStream(file, CompressionMode.Compress);
        using var document = new MemoryStream();
        WriteBytes(document, 1, entry.ToArray());
        deflate.Write(document.ToArray());
    }

    public static byte[] BuildManifest(IReadOnlyDictionary<string, byte[]> files)
    {
        using var payload = new MemoryStream();
        foreach (var (name, content) in files)
        {
            using var mapping = new MemoryStream();
            WriteBytes(mapping, 1, Encoding.UTF8.GetBytes(name.Replace('/', '\\')));
            WriteNumber(mapping, 2, (ulong)content.Length);
            WriteNumber(mapping, 3, 0);
            WriteBytes(mapping, 5, SHA1.HashData(content));
            WriteBytes(payload, 1, mapping.ToArray());
        }

        using var manifest = new MemoryStream();
        WriteUInt32(manifest, 0x71F617D0);
        WriteUInt32(manifest, (uint)payload.Length);
        manifest.Write(payload.ToArray());
        WriteUInt32(manifest, 0x32C415AB);
        return manifest.ToArray();
    }

    private static void WriteNumber(Stream stream, int field, ulong value)
    {
        WriteVarint(stream, (ulong)field << 3);
        WriteVarint(stream, value);
    }

    private static void WriteBytes(Stream stream, int field, byte[] value)
    {
        WriteVarint(stream, ((ulong)field << 3) | 2);
        WriteVarint(stream, (ulong)value.Length);
        stream.Write(value);
    }

    private static void WriteVarint(Stream stream, ulong value)
    {
        while (value >= 0x80)
        {
            stream.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }

        stream.WriteByte((byte)value);
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        stream.Write(buffer);
    }
}
