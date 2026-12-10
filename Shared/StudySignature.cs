using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace OpenStudyKit;

internal static class StudySignature
{
    internal static byte[] Read(ZipArchive zip, string name, int limit, bool optional = false)
    {
        var entry = zip.GetEntry(name);
        if (entry is null && optional) return [];
        if (entry is null || entry.Length > limit) throw new InvalidDataException($"Missing or oversized entry: {name}");
        using var stream = entry.Open();
        var bytes = new byte[(int)entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Invalid ZIP entry length.");
        return bytes;
    }

    internal static string Code(byte[] signature) =>
        (System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(signature)) % 10000)
            .ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    internal static byte[] Digest(byte[] config, byte[] consent)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("OpenStudyKit signed study v1"u8);
        hash.AppendData(SHA256.HashData(config));
        hash.AppendData(SHA256.HashData(consent));
        return hash.GetHashAndReset();
    }
}
