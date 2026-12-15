using System.Buffers.Binary;
using System.IO.Compression;

namespace Weightless.Artifacts;

// Canonical store profile. Verification walks bounded local records, then compares all
// headers, CRCs and central directory bytes against the canonical .NET ZIP writer.
internal static class StoredZip
{
    internal static byte[] Write(IEnumerable<KeyValuePair<string, byte[]>> entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true, Format.Utf8))
        {
            foreach (var (name, bytes) in entries)
            {
                Format.Require(buffer.Length + bytes.Length <= Format.MaxZip, "Archive exceeds format size limit.");
                var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                entry.ExternalAttributes = 0;
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }
        Format.Require(buffer.Length <= Format.MaxZip, "Archive exceeds format size limit.");
        var zip = buffer.ToArray();
        // Pin the creator and minimum extractor versions and UTF-8 flag across platforms,
        // including zero-length entries for which ZipArchive can use different flag bits.
        var central = (int)U32(zip, zip.Length - 6);
        var count = U16(zip, zip.Length - 12);
        for (int i = 0; i < count; i++)
        {
            var local = (int)U32(zip, central + 42);
            Put16(zip, local + 4, 20);
            Put16(zip, local + 6, 0x800);
            Put16(zip, central + 4, 20);
            Put16(zip, central + 6, 20);
            Put16(zip, central + 8, 0x800);
            central += 46 + U16(zip, central + 28);
        }
        return zip;
    }

    internal static Dictionary<string, byte[]> Read(byte[] zip)
    {
        Format.Require(zip.Length is >= 22 and <= Format.MaxZip, "ZIP size outside profile.");
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var offset = 0;
        string? last = null;
        while (offset <= zip.Length - 30 && U32(zip, offset) == 0x04034b50)
        {
            Format.Require(entries.Count < Format.MaxEntries, "Too many ZIP entries.");
            var size = U32(zip, offset + 18);
            var nameLength = U16(zip, offset + 26);
            var start = offset + 30 + nameLength;
            Format.Require(nameLength is > 0 and <= 512 && U16(zip, offset + 6) == 0x800 &&
                U16(zip, offset + 8) == 0 && U32(zip, offset + 22) == size && U16(zip, offset + 28) == 0 &&
                size <= (entries.Count == 0 ? Format.MaxManifest : Format.MaxFile) && start + size <= zip.Length,
                "Unsupported ZIP local record.");
            var path = Format.Utf8.GetString(zip.AsSpan(offset + 30, nameLength));
            Format.PathName(path);
            Format.Require(entries.Count == 0 ? path == "manifest.json" :
                path != "manifest.json" && (last is null || StringComparer.Ordinal.Compare(last, path) < 0),
                "Invalid ZIP entry order.");
            if (entries.Count != 0) last = path;
            entries.Add(path, zip.AsSpan(start, (int)size).ToArray());
            offset = start + (int)size;
        }

        Format.Require(entries.Count != 0 && zip.AsSpan().SequenceEqual(Write(entries)),
            "ZIP headers, CRCs, layout or central directory differ from the canonical archive.", ArtifactError.Corrupt);
        return entries;
    }

    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    private static void Put16(byte[] bytes, int offset, ushort value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset, 2), value);
}
