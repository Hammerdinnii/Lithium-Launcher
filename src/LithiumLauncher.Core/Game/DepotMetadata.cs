using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace LithiumLauncher.Core.Game;

public sealed record DepotFile(string RelativePath, long Size, string Sha1);

public static class DepotMetadata
{
    public const string FolderName = ".DepotDownloader";

    private const uint PayloadMagic = 0x71F617D0;
    private const uint EndOfManifestMagic = 0x32C415AB;
    private const uint DirectoryFlag = 64;
    private const int MaxConfigBytes = 1024 * 1024;

    public static string GetFolder(string installDirectory) => Path.Combine(installDirectory, FolderName);

    public static string GetManifestPath(string installDirectory, uint depotId, ulong manifestId) =>
        Path.Combine(GetFolder(installDirectory), $"{depotId}_{manifestId}.manifest");

    public static IReadOnlyDictionary<uint, ulong> ReadInstalledManifests(string installDirectory)
    {
        var path = Path.Combine(GetFolder(installDirectory), "depot.config");
        var installed = new Dictionary<uint, ulong>();
        if (!File.Exists(path))
        {
            return installed;
        }

        try
        {
            using var file = File.OpenRead(path);
            using var inflated = new DeflateStream(file, CompressionMode.Decompress);
            var reader = new ProtobufReader(ReadLimited(inflated, MaxConfigBytes));
            while (reader.Read())
            {
                if (reader.FieldNumber != 1)
                {
                    continue;
                }

                uint depot = 0;
                ulong manifest = 0;
                var entry = new ProtobufReader(reader.Bytes);
                while (entry.Read())
                {
                    if (entry.FieldNumber == 1)
                    {
                        depot = checked((uint)entry.Number);
                    }
                    else if (entry.FieldNumber == 2)
                    {
                        manifest = entry.Number;
                    }
                }

                installed[depot] = manifest;
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or OverflowException or IOException)
        {
            installed.Clear();
        }

        return installed;
    }

    public static bool HasIntactManifest(string manifestPath)
    {
        var checksumPath = manifestPath + ".sha";
        if (!File.Exists(manifestPath) || !File.Exists(checksumPath))
        {
            return false;
        }

        using var stream = File.OpenRead(manifestPath);
        return SHA1.HashData(stream).AsSpan().SequenceEqual(File.ReadAllBytes(checksumPath));
    }

    public static IReadOnlyList<DepotFile> ReadManifest(string manifestPath) => ParseManifest(File.ReadAllBytes(manifestPath));

    public static IReadOnlyList<DepotFile> ParseManifest(ReadOnlySpan<byte> data)
    {
        var files = new List<DepotFile>();
        var foundPayload = false;
        while (data.Length >= 4)
        {
            var magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
            data = data[4..];
            if (magic == EndOfManifestMagic)
            {
                break;
            }

            if (data.Length < 4)
            {
                throw new InvalidDataException("The Steam manifest ended early.");
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data);
            data = data[4..];
            if (length > data.Length)
            {
                throw new InvalidDataException("The Steam manifest ended early.");
            }

            if (magic == PayloadMagic)
            {
                ReadPayload(data[..(int)length], files);
                foundPayload = true;
            }

            data = data[(int)length..];
        }

        return foundPayload ? files : throw new InvalidDataException("The Steam manifest has no file list.");
    }

    private static void ReadPayload(ReadOnlySpan<byte> payload, List<DepotFile> files)
    {
        var reader = new ProtobufReader(payload);
        while (reader.Read())
        {
            if (reader.FieldNumber != 1)
            {
                continue;
            }

            var name = "";
            ulong size = 0;
            ulong flags = 0;
            var hash = "";
            var mapping = new ProtobufReader(reader.Bytes);
            while (mapping.Read())
            {
                switch (mapping.FieldNumber)
                {
                    case 1:
                        name = Encoding.UTF8.GetString(mapping.Bytes);
                        break;
                    case 2:
                        size = mapping.Number;
                        break;
                    case 3:
                        flags = mapping.Number;
                        break;
                    case 5:
                        hash = Convert.ToHexString(mapping.Bytes);
                        break;
                }
            }

            if ((flags & DirectoryFlag) == 0 && name.Length > 0)
            {
                files.Add(new DepotFile(name.Replace('\\', '/'), checked((long)size), hash));
            }
        }
    }

    private static byte[] ReadLimited(Stream stream, int limit)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                throw new InvalidDataException("The depot configuration is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
