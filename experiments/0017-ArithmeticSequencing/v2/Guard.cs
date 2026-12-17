using Weightless;

internal readonly record struct Interval(int Minimum, int Maximum)
{
    public long Count => (long)Maximum - Minimum + 1;
    internal bool Contains(int input) => input >= Minimum && input <= Maximum;

    internal Interval Intersect(Interval other) =>
        new(Math.Max(Minimum, other.Minimum), Math.Min(Maximum, other.Maximum));
}

internal static class Guard
{
    internal static readonly Interval OriginalAdd = new(int.MinValue, int.MaxValue - 3);
    internal static readonly Interval OriginalMultiply = new(int.MinValue / 2 - 3, int.MaxValue / 2 - 3);
    internal static readonly Interval ReorderedMultiply = new(int.MinValue / 2, int.MaxValue / 2);
    // The lower numerator is even. The upper numerator is positive and division rounds down.
    internal static readonly Interval ReorderedAdd = new((int)((int.MinValue - 6L) / 2), (int)((int.MaxValue - 6L) / 2));
    internal static readonly Interval OriginalSuccess = OriginalAdd.Intersect(OriginalMultiply);
    internal static readonly Interval ReorderedSuccess = ReorderedMultiply.Intersect(ReorderedAdd);

    internal static bool Admits(Overflow policy, int input, bool observeFaultOperation)
    {
        if (policy == Overflow.Wrapping)
            return true;
        var originalFault = OriginalFault(input);
        var reorderedFault = ReorderedFault(input);
        return (originalFault is null) == (reorderedFault is null)
            && (!observeFaultOperation || originalFault == reorderedFault);
    }

    internal static Arithmetic? OriginalFault(int input) =>
        !OriginalAdd.Contains(input) ? Arithmetic.Add : !OriginalMultiply.Contains(input) ? Arithmetic.Multiply : null;

    internal static Arithmetic? ReorderedFault(int input) =>
        !ReorderedMultiply.Contains(input) ? Arithmetic.Multiply : !ReorderedAdd.Contains(input) ? Arithmetic.Add : null;
}
