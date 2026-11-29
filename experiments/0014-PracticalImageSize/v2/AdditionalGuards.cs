internal sealed record GuardFixture(string Name, InputGuard First, InputGuard Second, Func<int, int, int> Reference);

// Separate public workloads for amortization. Each C# body supplies its own guard policy and diagnostics.
internal static class AdditionalGuards
{
    internal static readonly GuardFixture[] Cases =
    [
        new("stock-receipt", new(0, 0, "onHand"), new(1, 1, "received"), StockReceipt),
        new("meter-correction", new(1, -64, "correction"), new(0, 0, "reading"), MeterCorrection),
        new("reserve-allocation", new(0, 64, "reserve"), new(1, 63, "allocation"), ReserveAllocation),
        new("ledger-carry", new(0, int.MinValue, "carry"), new(1, -65, "change"), LedgerCarry),
        new("saturated-start", new(0, int.MaxValue, "start"), new(1, int.MinValue, "offset"), SaturatedStart)
    ];

    private static int StockReceipt(int onHand, int received)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(onHand);
        ArgumentOutOfRangeException.ThrowIfLessThan(received, 1);
        return checked(onHand + received);
    }

    private static int MeterCorrection(int reading, int correction)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(correction, -64);
        ArgumentOutOfRangeException.ThrowIfNegative(reading);
        return checked(reading + correction);
    }

    private static int ReserveAllocation(int reserve, int allocation)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(reserve, 64);
        ArgumentOutOfRangeException.ThrowIfLessThan(allocation, 63);
        return checked(reserve + allocation);
    }

    private static int LedgerCarry(int carry, int change)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(carry, int.MinValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(change, -65);
        return checked(carry + change);
    }

    private static int SaturatedStart(int start, int offset)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(start, int.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(offset, int.MinValue);
        return checked(start + offset);
    }
}
