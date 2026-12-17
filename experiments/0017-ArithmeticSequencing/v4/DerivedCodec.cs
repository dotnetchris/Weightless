using Weightless;
using static Weightless.GraphValidation;

internal enum AffineMode : byte { Direct, Widened, Guarded }

internal sealed record AffineGuard(int Minimum, int Maximum, RepeatImage Fallback)
{
    internal bool Contains(int input) => input >= Minimum && input <= Maximum;
}

internal sealed record AffineExecution(Outcome Outcome, string Path, string? FaultOperation = null, int? FaultStep = null);

internal sealed record AffineImage(Overflow Policy, AffineMode Mode, int Factor, int Offset, AffineGuard? Guard = null)
{
    internal AffineExecution Run(int input)
    {
        if (Guard is { } guard && !guard.Contains(input))
        {
            var original = guard.Fallback.Expand().Run(input);
            return new AffineExecution(original.Outcome, "Fallback", original.Fault?.Operation, original.Fault?.Number);
        }

        if (Mode != AffineMode.Direct)
        {
            var widened = (long)Factor * input + Offset;
            var result = Outcome.Observe(() => Policy == Overflow.Checked
                ? checked((int)widened) : unchecked((int)widened));
            return new AffineExecution(result, "Widened", result.ExceptionType is null ? null : "Narrow");
        }

        var product = Outcome.Observe(() => Policy == Overflow.Checked ? checked(Factor * input) : unchecked(Factor * input));
        if (product.Value is not int value)
            return new AffineExecution(product, "Direct", nameof(Arithmetic.Multiply), 1);
        var sum = Outcome.Observe(() => Policy == Overflow.Checked ? checked(value + Offset) : unchecked(value + Offset));
        return new AffineExecution(sum, "Direct", sum.ExceptionType is null ? null : nameof(Arithmetic.Add),
            sum.ExceptionType is null ? null : 2);
    }
}

// WAF v1 stores the affine coefficients and, in guarded mode, the inclusive bounds and complete fallback wire.
internal static class DerivedCodec
{
    private static ReadOnlySpan<byte> Header => "WAF\x01"u8;
    private const int MaxFallbackBytes = 6 * SequenceCodec.MaxOperations + 10;

    internal static byte[] Encode(AffineImage image)
    {
        Require(image.Mode is AffineMode.Direct or AffineMode.Widened or AffineMode.Guarded
            && (image.Mode == AffineMode.Guarded) == (image.Guard is not null), "Invalid affine mode or guard.");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Header);
        SequenceCodec.WritePolicy(writer, image.Policy);
        writer.Write((byte)image.Mode);
        SequenceCodec.WriteOperation(writer, new Operation(Arithmetic.Multiply, image.Factor));
        SequenceCodec.WriteOperation(writer, new Operation(Arithmetic.Add, image.Offset));
        if (image.Guard is { } guard)
        {
            Require(guard.Minimum <= guard.Maximum && image.Policy == Overflow.Checked && guard.Fallback.Policy == image.Policy,
                "Invalid affine guard bounds or fallback policy.");
            writer.Write(guard.Minimum);
            writer.Write(guard.Maximum);
            var fallback = RepeatCodec.Encode(guard.Fallback);
            writer.Write7BitEncodedInt(fallback.Length);
            writer.Write(fallback);
        }
        return stream.ToArray();
    }

    internal static AffineImage Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new BinaryReader(stream);
            Require(reader.ReadBytes(Header.Length).AsSpan().SequenceEqual(Header), "Invalid WAF header.");
            var policy = SequenceCodec.ReadPolicy(reader);
            var mode = (AffineMode)reader.ReadByte();
            Require(mode is AffineMode.Direct or AffineMode.Widened or AffineMode.Guarded, "Unknown affine mode.");
            var factor = SequenceCodec.ReadOperation(reader);
            var offset = SequenceCodec.ReadOperation(reader);
            Require(factor.Code == Arithmetic.Multiply && offset.Code == Arithmetic.Add, "Invalid affine coefficients.");
            AffineGuard? guard = null;
            if (mode == AffineMode.Guarded)
            {
                var minimum = reader.ReadInt32();
                var maximum = reader.ReadInt32();
                var length = reader.Read7BitEncodedInt();
                Require(length > 0 && length <= MaxFallbackBytes && length <= stream.Length - stream.Position,
                    "Invalid affine fallback length.");
                guard = new AffineGuard(minimum, maximum, RepeatCodec.Decode(reader.ReadBytes(length)));
            }
            var image = new AffineImage(policy, mode, factor.Operand, offset.Operand, guard);
            Require(bytes.AsSpan().SequenceEqual(Encode(image)), "Noncanonical WAF encoding or trailing bytes.");
            return image;
        }
        catch (Exception exception) when (exception is EndOfStreamException or FormatException)
        {
            throw new InvalidDataException("Invalid or truncated WAF field.", exception);
        }
    }
}
