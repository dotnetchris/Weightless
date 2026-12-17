using System.Globalization;
using Weightless;
using static Weightless.GraphValidation;

internal enum Arithmetic : byte { Add = 1, Multiply }
internal readonly record struct Operation(Arithmetic Code, int Operand);
internal sealed record Sequence(Overflow Policy, Operation[] Operations)
{
    internal Execution Run(int input)
    {
        var value = input;
        var trace = new List<Step>(Operations.Length);
        for (var index = 0; index < Operations.Length; index++)
        {
            var operation = Operations[index];
            var result = Outcome.Observe(() => Apply(operation, value));
            trace.Add(new Step(index + 1, operation.Code.ToString(), operation.Operand, value, result));
            if (result.Value is not int next)
                return new Execution(result, trace.ToArray());
            value = next;
        }
        return new Execution(new Outcome(value, null), trace.ToArray());
    }

    private int Apply(Operation operation, int value) => operation.Code switch
    {
        Arithmetic.Add => Policy == Overflow.Checked
            ? checked(value + operation.Operand) : unchecked(value + operation.Operand),
        Arithmetic.Multiply => Policy == Overflow.Checked
            ? checked(value * operation.Operand) : unchecked(value * operation.Operand),
        _ => throw new InvalidDataException("Unknown arithmetic operation.")
    };
}

internal sealed record Step(int Number, string Operation, int Operand, int Before, Outcome Result);
internal sealed record Execution(Outcome Outcome, Step[] Trace)
{
    public Step? Fault => Outcome.ExceptionType is null ? null : Trace[^1];
}

internal sealed record Outcome(int? Value, string? ExceptionType)
{
    public string Display => Value?.ToString(CultureInfo.InvariantCulture) ?? ExceptionType!;

    internal static Outcome Observe(Func<int> run)
    {
        try { return new Outcome(run(), null); }
        catch (OverflowException) { return new Outcome(null, nameof(OverflowException)); }
    }
}

// WAS v1 stores the global policy, an unsigned count and signed ZigZag operands.
internal static class SequenceCodec
{
    internal const int MaxOperations = 4096;
    private static ReadOnlySpan<byte> Header => "WAS\x01"u8;

    internal static byte[] Encode(Sequence sequence)
    {
        Require(sequence.Operations.Length <= MaxOperations, "Too many arithmetic operations.");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Header);
        WritePolicy(writer, sequence.Policy);
        writer.Write7BitEncodedInt(sequence.Operations.Length);
        foreach (var operation in sequence.Operations)
            WriteOperation(writer, operation);
        return stream.ToArray();
    }

    internal static Sequence Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new BinaryReader(stream);
            Require(reader.ReadBytes(Header.Length).AsSpan().SequenceEqual(Header), "Invalid WAS header.");
            var policy = ReadPolicy(reader);
            var count = reader.Read7BitEncodedInt();
            Require(count >= 0 && count <= MaxOperations && count <= (stream.Length - stream.Position) / 2,
                "Invalid arithmetic operation count or truncated records.");
            var operations = new Operation[count];
            for (var index = 0; index < count; index++)
                operations[index] = ReadOperation(reader);
            var decoded = new Sequence(policy, operations);
            Require(bytes.AsSpan().SequenceEqual(Encode(decoded)), "Noncanonical WAS encoding or trailing bytes.");
            return decoded;
        }
        catch (Exception exception) when (exception is EndOfStreamException or FormatException)
        {
            throw new InvalidDataException("Invalid or truncated WAS field.", exception);
        }
    }

    internal static void WritePolicy(BinaryWriter writer, Overflow policy)
    {
        Require(policy is Overflow.Wrapping or Overflow.Checked, "Unknown arithmetic overflow policy.");
        writer.Write((byte)policy);
    }

    internal static Overflow ReadPolicy(BinaryReader reader)
    {
        var policy = (Overflow)reader.ReadByte();
        Require(policy is Overflow.Wrapping or Overflow.Checked, "Unknown arithmetic overflow policy.");
        return policy;
    }

    internal static void WriteOperation(BinaryWriter writer, Operation operation)
    {
        Require(operation.Code is Arithmetic.Add or Arithmetic.Multiply, "Unknown arithmetic operation.");
        writer.Write((byte)operation.Code);
        writer.Write7BitEncodedInt(unchecked((operation.Operand << 1) ^ (operation.Operand >> 31)));
    }

    internal static Operation ReadOperation(BinaryReader reader)
    {
        var code = (Arithmetic)reader.ReadByte();
        Require(code is Arithmetic.Add or Arithmetic.Multiply, "Unknown arithmetic operation.");
        var encoded = unchecked((uint)reader.Read7BitEncodedInt());
        return new Operation(code, (int)(encoded >> 1) ^ -(int)(encoded & 1));
    }
}
