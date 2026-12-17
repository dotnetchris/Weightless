using Weightless;
using static Weightless.GraphValidation;

internal sealed record RepeatImage(Overflow Policy, bool Repeated, int Copies, Operation[] Body)
{
    internal Sequence Expand()
    {
        var operations = new Operation[Copies * Body.Length];
        for (var copy = 0; copy < Copies; copy++)
            Body.CopyTo(operations, copy * Body.Length);
        return new Sequence(Policy, operations);
    }
}

// WAR v1 stores either a literal body or one repeat count and one ordered body.
internal static class RepeatCodec
{
    private static ReadOnlySpan<byte> Header => "WAR\x01"u8;

    internal static byte[] Encode(RepeatImage image)
    {
        Require(image.Repeated || image.Copies == 1, "A literal body has one copy.");
        ValidateCounts(image.Repeated, image.Copies, image.Body.Length);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Header);
        SequenceCodec.WritePolicy(writer, image.Policy);
        writer.Write((byte)(image.Repeated ? 1 : 0));
        if (image.Repeated)
            writer.Write7BitEncodedInt(image.Copies);
        writer.Write7BitEncodedInt(image.Body.Length);
        foreach (var operation in image.Body)
            SequenceCodec.WriteOperation(writer, operation);
        return stream.ToArray();
    }

    internal static RepeatImage Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new BinaryReader(stream);
            Require(reader.ReadBytes(Header.Length).AsSpan().SequenceEqual(Header), "Invalid WAR header.");
            var policy = SequenceCodec.ReadPolicy(reader);
            var mode = reader.ReadByte();
            Require(mode is 0 or 1, "Unknown repeat record type.");
            var repeated = mode == 1;
            var copies = repeated ? reader.Read7BitEncodedInt() : 1;
            var length = reader.Read7BitEncodedInt();
            ValidateCounts(repeated, copies, length);
            Require(length <= (stream.Length - stream.Position) / 2, "Truncated repeat body.");
            var body = new Operation[length];
            for (var index = 0; index < length; index++)
                body[index] = SequenceCodec.ReadOperation(reader);
            var image = new RepeatImage(policy, repeated, copies, body);
            Require(bytes.AsSpan().SequenceEqual(Encode(image)), "Noncanonical WAR encoding or trailing bytes.");
            return image;
        }
        catch (Exception exception) when (exception is EndOfStreamException or FormatException)
        {
            throw new InvalidDataException("Invalid or truncated WAR field.", exception);
        }
    }

    private static void ValidateCounts(bool repeated, int copies, int length)
    {
        Require(copies >= 0 && copies <= SequenceCodec.MaxOperations && length >= 0 && length <= SequenceCodec.MaxOperations,
            "Invalid WAR count.");
        Require(!repeated || length > 0, "A repeat record requires a nonempty body.");
        Require((long)copies * length <= SequenceCodec.MaxOperations, "Expanded repeat body is too large.");
    }
}
