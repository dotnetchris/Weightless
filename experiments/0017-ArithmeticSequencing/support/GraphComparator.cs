using System.Collections.Immutable;
using Weightless;
using static Weightless.GraphValidation;

internal static class GraphComparator
{
    internal static Graph Lower(Sequence sequence)
    {
        var nodes = ImmutableArray.CreateBuilder<Instruction>();
        var literals = new Dictionary<int, int>();
        var accumulator = 0;
        foreach (var operation in sequence.Operations)
        {
            int right;
            if (operation.Code == Arithmetic.Add)
            {
                if (!literals.TryGetValue(operation.Operand, out right))
                {
                    right = nodes.Count + 1;
                    nodes.Add(new Literal(ValueKind.Int32, operation.Operand));
                    literals.Add(operation.Operand, right);
                }
            }
            else
            {
                Require(operation == new Operation(Arithmetic.Multiply, 2), "Only doubling has a graph lowering.");
                right = accumulator;
            }
            nodes.Add(new Addition(ValueKind.Int32, sequence.Policy, accumulator, right));
            accumulator = nodes.Count;
        }
        nodes.Add(new Return(accumulator));
        return new Graph(Postcondition.None, [new Function(ValueKind.Int32, [ValueKind.Int32], nodes.ToImmutable())]);
    }

    internal static void Save(string directory, string name, Sequence sequence)
    {
        var graph = Lower(sequence);
        File.WriteAllBytes(Path.Combine(directory, name + ".packed.wlp"), GraphCodec.Encode(graph, EncodingKind.Packed));
        File.WriteAllBytes(Path.Combine(directory, name + ".run.wlp"), RunPackedCodec.Encode(graph));
    }

    internal static (Graph Packed, Graph Run, byte[] PackedBytes, byte[] RunBytes) Reopen(
        string directory, string name, Sequence source)
    {
        var packedBytes = File.ReadAllBytes(Path.Combine(directory, name + ".packed.wlp"));
        var runBytes = File.ReadAllBytes(Path.Combine(directory, name + ".run.wlp"));
        var packed = GraphCodec.Decode(packedBytes, EncodingKind.Packed);
        var run = RunPackedCodec.Decode(runBytes);
        Require(packed.Matches(Lower(source)) && packed.Matches(run), $"Incorrect lowered graph for {name}.");
        Require(packedBytes.AsSpan().SequenceEqual(GraphCodec.Encode(packed, EncodingKind.Packed))
            && runBytes.AsSpan().SequenceEqual(RunPackedCodec.Encode(run)), $"Changed graph bytes for {name}.");
        return (packed, run, packedBytes, runBytes);
    }

    internal static Outcome Observe(Graph graph, int input)
    {
        var result = Interpreter.Observe(graph, [input]);
        Require(result.Output.Length == 0 && result.Effects.Length == 0 && result.Buffers.Length == 0,
            "The lowered graph produced unexpected effects.");
        return new Outcome((int?)result.Value, result.ExceptionType);
    }
}
