using System.Buffers.Binary;

namespace Weightless.Research.PracticalSize;

public static class BundleDecoder
{
    private const int EntryCount = 3;
    private const int EntryBytes = 8;
    private const int HeaderBytes = 4 + EntryCount * EntryBytes;

    // Entries 0, 1 and 2 are guard, mapping and history. Each has two ranges.
    // The same reader handles disjoint and shared ranges.
    public static byte[] Read(byte[] bundle, int entry)
    {
        if (bundle.Length < HeaderBytes || !bundle.AsSpan(0, 4).SequenceEqual("WIB\x01"u8))
            throw new InvalidDataException("Invalid practical bundle header.");
        if ((uint)entry >= EntryCount)
            throw new InvalidDataException("Unknown practical bundle entry.");

        var descriptor = bundle.AsSpan(4 + entry * EntryBytes, EntryBytes);
        var first = ReadRange(bundle, descriptor[..4]);
        var second = ReadRange(bundle, descriptor[4..]);
        var image = new byte[first.Length + second.Length];
        first.CopyTo(image);
        second.CopyTo(image.AsSpan(first.Length));
        return image;
    }

    private static ReadOnlySpan<byte> ReadRange(byte[] bundle, ReadOnlySpan<byte> descriptor)
    {
        var offset = BinaryPrimitives.ReadUInt16LittleEndian(descriptor);
        var length = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[2..]);
        if (offset < HeaderBytes || offset + length > bundle.Length)
            throw new InvalidDataException("Practical bundle range is outside the payload.");
        return bundle.AsSpan(offset, length);
    }
}
