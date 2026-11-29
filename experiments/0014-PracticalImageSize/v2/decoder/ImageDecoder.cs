namespace Weightless.Research.PracticalSize;

// Expand only the changed fields. The host then uses the original typed decoders.
public static class ImageDecoder
{
    public static byte[] Expand(byte[] image)
    {
        if (image.Length < 4 || image[3] != 2)
            throw new InvalidDataException("Expected a compact v2 practical image.");

        try
        {
            using var source = new MemoryStream(image, writable: false) { Position = 4 };
            using var reader = new BinaryReader(source);
            using var output = new MemoryStream();
            using var writer = new BinaryWriter(output);
            writer.Write(image.AsSpan(0, 3));
            writer.Write((byte)1);

            var family = image.AsSpan(0, 3);
            if (family.SequenceEqual("WIG"u8))
                ExpandGuards(reader, writer);
            else if (family.SequenceEqual("WPM"u8))
                ExpandReceivers(reader, writer);
            else if (family.SequenceEqual("WBH"u8))
                RestoreHistorySlots(reader, writer);
            else
                throw new InvalidDataException("Unknown practical image family.");

            writer.Write(image.AsSpan((int)source.Position));
            return output.ToArray();
        }
        catch (Exception error) when (error is EndOfStreamException or FormatException)
        {
            throw new InvalidDataException("Invalid or truncated compact field.", error);
        }
    }

    private static void ExpandGuards(BinaryReader reader, BinaryWriter writer)
    {
        var count = reader.ReadByte();
        if (count != 2)
            throw new InvalidDataException("Expected two ordered guards.");
        writer.Write(count);
        for (var index = 0; index < count; index++)
        {
            writer.Write(reader.ReadByte()); // Opcode
            writer.Write(reader.ReadByte()); // Operand
            var start = reader.BaseStream.Position;
            var bits = unchecked((uint)reader.Read7BitEncodedInt());
            var width = (int)(reader.BaseStream.Position - start);
            if (width > 1 && bits >> (7 * (width - 1)) == 0)
                throw new InvalidDataException("Non-minimal guard bound.");
            writer.Write((int)(bits >> 1) ^ -((int)bits & 1));
            var name = ReadName(reader);
            writer.Write((byte)name.Length);
            writer.Write(name);
        }
    }

    private static void ExpandReceivers(BinaryReader reader, BinaryWriter writer)
    {
        var count = reader.ReadByte();
        if (count != 2)
            throw new InvalidDataException("Expected two stock receivers.");
        writer.Write(count);
        var first = ReadName(reader);
        writer.Write((byte)first.Length);
        writer.Write(first);

        var prefix = reader.ReadByte();
        if (prefix > first.Length)
            throw new InvalidDataException("Receiver prefix exceeds the preceding name.");
        var suffix = ReadName(reader);
        if (prefix + suffix.Length > byte.MaxValue)
            throw new InvalidDataException("Reconstructed receiver name is too long.");
        writer.Write((byte)(prefix + suffix.Length));
        writer.Write(first.AsSpan(0, prefix));
        writer.Write(suffix);
    }

    private static byte[] ReadName(BinaryReader reader)
    {
        var length = reader.ReadByte();
        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
            throw new EndOfStreamException();
        return bytes;
    }

    private static void RestoreHistorySlots(BinaryReader reader, BinaryWriter writer)
    {
        writer.Write(reader.ReadByte()); // ForEach
        writer.Write((byte)0); // int opening
        writer.Write((byte)1); // int[] deltas
        writer.Write(reader.ReadByte()); // CheckedStep
        writer.Write(reader.ReadByte()); // Append
        writer.Write((byte)2); // List<int> history
    }
}
