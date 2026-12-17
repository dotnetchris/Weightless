using Weightless;

internal sealed record ArithmeticCase(string Name, Sequence Sequence, Func<int, int> Reference, Func<int, int> First);

internal static class ArithmeticFixtures
{
    internal static IReadOnlyList<Overflow> Policies { get; } = [Overflow.Wrapping, Overflow.Checked];

    internal static IReadOnlyList<int> Inputs { get; } =
    [
        5, 0, -1, int.MinValue, int.MinValue + 1, int.MaxValue,
        -1_073_741_829, -1_073_741_828, -1_073_741_827, -1_073_741_826,
        -1_073_741_825, -1_073_741_824, -1_073_741_823,
        1_073_741_819, 1_073_741_820, 1_073_741_821, 1_073_741_822, 1_073_741_823, 1_073_741_824, 1_073_741_825,
        int.MaxValue - 4, int.MaxValue - 3, int.MaxValue - 2, int.MaxValue - 1
    ];

    internal static ArithmeticCase[] Cases(Overflow policy)
    {
        Operation add3 = new(Arithmetic.Add, 3);
        Operation add6 = new(Arithmetic.Add, 6);
        Operation doubleValue = new(Arithmetic.Multiply, 2);
        if (policy == Overflow.Checked)
            return
            [
                new("A", new(policy, [add3, doubleValue]), x => checked((x + 3) * 2), x => checked(x + 3)),
                new("B", new(policy, [doubleValue, add3]), x => checked((x * 2) + 3), x => checked(x * 2)),
                new("C", new(policy, [doubleValue, add6]), x => checked((x * 2) + 6), x => checked(x * 2)),
                new("add-forward", new(policy, [add3, add6]), x => checked((x + 3) + 6), x => checked(x + 3)),
                new("add-reversed", new(policy, [add6, add3]), x => checked((x + 6) + 3), x => checked(x + 6))
            ];
        return
        [
            new("A", new(policy, [add3, doubleValue]), x => unchecked((x + 3) * 2), x => unchecked(x + 3)),
            new("B", new(policy, [doubleValue, add3]), x => unchecked((x * 2) + 3), x => unchecked(x * 2)),
            new("C", new(policy, [doubleValue, add6]), x => unchecked((x * 2) + 6), x => unchecked(x * 2)),
            new("add-forward", new(policy, [add3, add6]), x => unchecked((x + 3) + 6), x => unchecked(x + 3)),
            new("add-reversed", new(policy, [add6, add3]), x => unchecked((x + 6) + 3), x => unchecked(x + 6))
        ];
    }
}
