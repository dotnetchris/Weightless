using Weightless.Research.BalanceHistory;
using Weightless.Research.InputGuards;
using Weightless.Research.PropertyMapping;

internal sealed record Check(string Representation, string Suite, string Case, object? Expected, object? Actual,
    bool Match, bool Control);

internal sealed class BehaviorChecks
{
    internal List<Check> Results { get; } = [];

    internal void Add(string representation, string suite, string name, object? expected, object? actual, bool match,
        bool control = false) => Results.Add(new(representation, suite, name, expected, actual, match, control));

    internal void Equal<T>(string representation, string suite, string name, T expected, T actual, bool control = false) =>
        Add(representation, suite, name, expected, actual, EqualityComparer<T>.Default.Equals(expected, actual), control);

    internal void RunInventory(string representation, Func<string, byte[]> load)
    {
        var inventory = InventoryWorkflow.Check(load);
        foreach (var row in inventory.Cases)
            Add(representation, "inventory", row.Input.Name, new { row.Input, Observation = row.Reference },
                row.Decoded, row.Match);
        foreach (var row in inventory.Controls)
            Add(representation, "inventory", row.Change, new { row.Input, Observation = row.Expected },
                row.Actual, row.Match, control: true);
    }

    internal void RunGuards(string representation, GuardPlan explicitPlan, GuardPlan helperPlan)
    {
        int[] values = [int.MinValue, -2, -1, 0, 1, int.MaxValue];
        foreach (var a in values)
        foreach (var b in values)
        {
            var input = FormattableString.Invariant($"({a},{b})");
            Equal(representation, "guard-if", input,
                ObserveGuard(() => new GuardObservation(GuardedAdd.WithIf(a, b))),
                ObserveGuard(() => explicitPlan.Execute(a, b)));
            Equal(representation, "guard-helper", input,
                ObserveGuard(() => new GuardObservation(GuardedAdd.WithHelper(a, b))),
                ObserveGuard(() => helperPlan.Execute(a, b)));
        }
        Equal(representation, "guard-if", "admitted checked overflow (Int32.MaxValue,1)",
            new GuardObservation(null, nameof(OverflowException)),
            ObserveGuard(() => explicitPlan.Execute(int.MaxValue, 1)));
    }

    internal void RunMapping(string representation, MappingPlan canonical, MappingPlan reversed, MappingPlan swapped)
    {
        var start = new RowState("SKU-42", 8, 4);
        (string Name, StockUpdate Update)[] cases =
        [
            ("ordinary", new(17, 3)), ("zero", new(0, 0)),
            ("idempotent", new(8, 4)), ("rejected-second-write", new(17, -2))
        ];
        foreach (var (name, update) in cases)
        {
            var expected = ObserveMap(StockMapping.Apply, update, start.Create());
            var actual = ObserveMap(canonical.Execute, update, start.Create());
            Add(representation, "mapping", name, new { Start = start, Update = update, Observation = expected },
                actual, actual == expected);
        }
        Equal(representation, "mapping", "reversed setters (17,-2)",
            new MapOutcome(null, nameof(ArgumentOutOfRangeException), "value", -2, start),
            ObserveMap(reversed.Execute, new StockUpdate(17, -2), start.Create()), control: true);
        Equal(representation, "mapping", "swapped getters (17,3)",
            new MapOutcome(true, null, null, null, start with { OnHand = 3, ReorderPoint = 17 }),
            ObserveMap(swapped.Execute, new StockUpdate(17, 3), start.Create()), control: true);

        var first = start;
        var second = new RowState("SKU-7", 6, 2);
        (string Name, int Receiver, StockUpdate Update)[] steps =
        [
            ("other-row", 1, new(22, 5)), ("first-update", 0, new(17, 3)),
            ("late-rejection", 0, new(20, -2)), ("after-rejection", 0, new(21, 1))
        ];
        StockRow[] referenceRows = [first.Create(), second.Create()];
        StockRow[] decodedRows = [first.Create(), second.Create()];
        foreach (var (name, receiver, update) in steps)
        {
            var expected = Trace(StockMapping.Apply, referenceRows, receiver, update);
            var actual = Trace(canonical.Execute, decodedRows, receiver, update);
            Add(representation, "mapping-session", name,
                new { InitialRows = new[] { first, second }, Receiver = receiver, Update = update, Observation = expected },
                actual, actual == expected);
        }
    }

    internal void RunHistory(string representation, HistoryPlan canonical, HistoryPlan appendDelta, HistoryPlan staged)
    {
        HistoryInput[] inputs =
        [
            new("empty", 10, [], [90]),
            new("singleton", 10, [3], []),
            new("duplicate-and-negative", 10, [3, 0, -2], [90]),
            new("first-overflow", int.MaxValue, [1], [90]),
            new("late-upper-overflow", int.MaxValue - 1, [1, 1], [90]),
            new("late-lower-overflow", int.MinValue + 1, [-1, -1], []),
            new("longer", 42, Enumerable.Range(0, 257).Select(index => index % 7 - 3).ToArray(), [99, -99])
        ];
        foreach (var input in inputs)
            Compare("history", input, ObserveHistory(input, ReferenceHistory), ObserveHistory(input, canonical.Execute));

        Compare("history-control", inputs[2], new(new HistoryResult(11), [90, 3, 0, -2], [3, 0, -2]),
            ObserveHistory(inputs[2], appendDelta.Execute), control: true);
        Compare("history-control", inputs[4], new(new HistoryResult(null, nameof(OverflowException)), [90], [1, 1]),
            ObserveHistory(inputs[4], staged.Execute), control: true);

        void Compare(string suite, HistoryInput input, HistoryOutcome expected, HistoryOutcome actual, bool control = false) =>
            Add(representation, suite, input.Name, new { Input = input, Observation = expected }, actual,
                expected.Result == actual.Result && expected.History.SequenceEqual(actual.History) &&
                expected.Deltas.SequenceEqual(actual.Deltas), control);
    }

    internal static GuardObservation ObserveGuard(Func<GuardObservation> run)
    {
        try
        {
            return run();
        }
        catch (ArgumentOutOfRangeException error)
        {
            return new(null, error.GetType().Name, error.ParamName, (int?)error.ActualValue);
        }
        catch (OverflowException error)
        {
            return new(null, error.GetType().Name);
        }
    }

    private static MapTrace Trace(Func<StockUpdate, StockRow, StockRow> run, StockRow[] rows, int receiver,
        StockUpdate update) => new(ObserveMap(run, update, rows[receiver]), RowState.Capture(rows[0]), RowState.Capture(rows[1]));

    private static MapOutcome ObserveMap(Func<StockUpdate, StockRow, StockRow> run, StockUpdate update, StockRow row)
    {
        try
        {
            return new(ReferenceEquals(run(update, row), row), null, null, null, RowState.Capture(row));
        }
        catch (ArgumentOutOfRangeException error)
        {
            return new(null, error.GetType().Name, error.ParamName, (int?)error.ActualValue, RowState.Capture(row));
        }
    }

    private static HistoryResult ReferenceHistory(int opening, int[] deltas, List<int> history)
    {
        try
        {
            return new(BalanceHistory.Append(opening, deltas, history));
        }
        catch (OverflowException error)
        {
            return new(null, error.GetType().Name);
        }
    }

    private static HistoryOutcome ObserveHistory(HistoryInput input, Func<int, int[], List<int>, HistoryResult> run)
    {
        var deltas = (int[])input.Deltas.Clone();
        var history = new List<int>(input.InitialHistory);
        var result = run(input.Opening, deltas, history);
        return new(result, history.ToArray(), deltas);
    }

    private sealed record RowState(string Sku, int OnHand, int ReorderPoint)
    {
        internal StockRow Create() => new(Sku) { OnHand = OnHand, ReorderPoint = ReorderPoint };
        internal static RowState Capture(StockRow row) => new(row.Sku, row.OnHand, row.ReorderPoint);
    }

    private sealed record MapOutcome(bool? ReturnedOriginal, string? Fault, string? Parameter, int? ActualValue, RowState Row);
    private sealed record MapTrace(MapOutcome Observation, RowState First, RowState Second);
    private sealed record HistoryInput(string Name, int Opening, int[] Deltas, int[] InitialHistory);
    private sealed record HistoryOutcome(HistoryResult Result, int[] History, int[] Deltas);
}
