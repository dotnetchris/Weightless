using Weightless;

internal static class CompactEncoder
{
    // Start from complete v1 bytes already written or validated by the parent codec.
    internal static byte[] Encode(ProgramKind kind, byte[] raw)
    {
        switch (kind)
        {
            case ProgramKind.Guard:
                GuardCodec.Decode(raw);
                break;
            case ProgramKind.Mapping:
                MappingCodec.Decode(raw);
                break;
            case ProgramKind.History:
                HistoryCodec.Decode(raw);
                break;
        }

        using var source = new MemoryStream(raw, writable: false) { Position = 4 };
        using var reader = new BinaryReader(source);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(raw.AsSpan(0, 3));
        writer.Write((byte)2);
        switch (kind)
        {
            case ProgramKind.Guard:
                CompactGuards(reader, writer);
                break;
            case ProgramKind.Mapping:
                CompactReceivers(reader, writer);
                break;
            case ProgramKind.History:
                writer.Write(reader.ReadByte()); // ForEach
                reader.ReadUInt16(); // Opening and array slots
                writer.Write(reader.ReadUInt16()); // CheckedStep and Append, in order
                reader.ReadByte(); // List slot
                break;
        }
        writer.Write(raw.AsSpan((int)source.Position));
        return output.ToArray();
    }

    private static void CompactGuards(BinaryReader reader, BinaryWriter writer)
    {
        var count = reader.ReadByte();
        writer.Write(count);
        for (var index = 0; index < count; index++)
        {
            writer.Write(reader.ReadByte()); // Opcode
            writer.Write(reader.ReadByte()); // Operand
            var bound = reader.ReadInt32();
            writer.Write7BitEncodedInt(unchecked((bound << 1) ^ (bound >> 31)));
            var name = reader.ReadBytes(reader.ReadByte());
            writer.Write((byte)name.Length);
            writer.Write(name);
        }
    }

    private static void CompactReceivers(BinaryReader reader, BinaryWriter writer)
    {
        writer.Write(reader.ReadByte()); // Count
        var first = reader.ReadBytes(reader.ReadByte());
        var second = reader.ReadBytes(reader.ReadByte());
        writer.Write((byte)first.Length);
        writer.Write(first);
        var prefix = 0;
        while (prefix < first.Length && prefix < second.Length && first[prefix] == second[prefix])
            prefix++;
        writer.Write((byte)prefix);
        writer.Write((byte)(second.Length - prefix));
        writer.Write(second.AsSpan(prefix));
    }

    internal static byte[] Bundle(byte[][] images, bool shareAdd)
    {
        using var payload = new MemoryStream();
        using var directory = new MemoryStream();
        using var writer = new BinaryWriter(directory);
        writer.Write("WIB\x01"u8);
        var checkedAdd = images[(int)ProgramKind.Guard][^Images.CheckedAddBytes..];
        GraphValidation.Require(images[(int)ProgramKind.History].AsSpan(^Images.CheckedAddBytes).SequenceEqual(checkedAdd),
            "Guard and history must end in the same checked Add bytes.");
        ushort sharedOffset = 0;
        for (var entry = 0; entry < images.Length; entry++)
        {
            var image = images[entry];
            if (entry == (int)ProgramKind.Mapping)
            {
                WriteRange(image);
                Describe(Position(), 0);
                continue;
            }

            WriteRange(image.AsSpan(0, image.Length - checkedAdd.Length));
            if (shareAdd && sharedOffset != 0)
                Describe(sharedOffset, checkedAdd.Length);
            else
            {
                sharedOffset = Position();
                WriteRange(checkedAdd);
            }
        }
        GraphValidation.Require(directory.Length == Images.BundleHeaderBytes, "Invalid practical bundle directory size.");
        payload.WriteTo(directory);
        return directory.ToArray();

        ushort Position() => checked((ushort)(Images.BundleHeaderBytes + payload.Position));
        void Describe(ushort offset, int length)
        {
            writer.Write(offset);
            writer.Write(checked((ushort)length));
        }
        void WriteRange(ReadOnlySpan<byte> bytes)
        {
            Describe(Position(), bytes.Length);
            payload.Write(bytes);
        }
    }
}
