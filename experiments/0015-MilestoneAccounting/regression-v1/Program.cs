using Weightless.Milestone;
using static Weightless.Milestone.Representation;

// Regression cases for the tenfold accounting rule. Every expected byte count is a literal worked out by hand,
// so a change to the rule's arithmetic cannot also change what the test expects.

var results = new List<(string Case, string? Failure)>();

// Two encoded programs: 200 + 200 = 400 baseline bytes and 20 + 16 = 36 candidate bytes, framing included.
static HeldOutProgram Ledger(long baseline = 200) => new("ledger", baseline, new Encoded(20), ObservationsMatch: true);
static HeldOutProgram Receipt(long baseline = 200, bool matches = true) => new("receipt", baseline, new Encoded(16), matches);
static SharedCost Vocabulary(long bytes) => new("vocabulary", bytes);
static Collection Of(string name, long vocabularyBytes, params HeldOutProgram[] programs) =>
    new(name, programs, [Vocabulary(vocabularyBytes)]);

// 1. Forgetting the vocabulary would count 36 bytes and pass. Counting it once gives 41, one over the 40-byte budget.
Case("five-byte vocabulary fails by one byte", () =>
{
    var result = MilestoneAccounting.Evaluate(Of("vocabulary-5", 5, Ledger(), Receipt()));
    return Expect(result, passed: false, baseline: 400, programs: 36, shared: 5, charged: 41, budget: 40, ratio: 400m / 41m)
        ?? ExpectFindings(result, (Shortfall.Ratio, "vocabulary-5"));
});

// 2. Exactly 10×. A strict inequality would fail here, and charging the vocabulary per program (36 + 2 × 4 = 44) would too.
Case("four-byte vocabulary passes at the boundary", () =>
{
    var result = MilestoneAccounting.Evaluate(Of("vocabulary-4", 4, Ledger(), Receipt()));
    return Expect(result, passed: true, baseline: 400, programs: 36, shared: 4, charged: 40, budget: 40, ratio: 10m)
        ?? ExpectFindings(result);
});

// 3. Every shared cost is charged, not only the vocabulary. A separate 1-byte decoder extension takes case 2 to 41 bytes.
//    Charging only the first shared cost would report 40 and pass.
Case("second shared cost is charged", () =>
{
    var result = MilestoneAccounting.Evaluate(new Collection("decoder-extension", [Ledger(), Receipt()],
        [Vocabulary(4), new SharedCost("decoder-extension", 1)]));
    return Expect(result, passed: false, baseline: 400, programs: 36, shared: 5, charged: 41, budget: 40, ratio: 400m / 41m)
        ?? ExpectFindings(result, (Shortfall.Ratio, "decoder-extension"));
});

// 4. The way to charge a vocabulary twice is to list it twice. The rule rejects the collection instead of guessing.
Case("a shared cost listed twice is rejected", () => ExpectThrows<ArgumentException>(() =>
    MilestoneAccounting.Evaluate(new Collection("listed-twice", [Ledger(), Receipt()], [Vocabulary(4), Vocabulary(4)]))));

// 5. Full coverage: an unrepresented program fails the collection. Dropping it would leave case 2, which passes.
//    The ratio is withheld so the represented subset cannot be published as the collection's result.
Case("unrepresented program fails the collection", () =>
{
    var hard = new HeldOutProgram("reconcile", 100, new Unrepresented(), ObservationsMatch: false);
    var result = MilestoneAccounting.Evaluate(Of("unrepresented", 4, Ledger(), Receipt(), hard));
    return Expect(result, passed: false, baseline: 500, programs: 36, shared: 4, charged: 40, budget: 50, ratio: null, count: 3)
        ?? ExpectFindings(result, (Shortfall.Coverage, "reconcile"));
});

// 6. Counted fallback: the stored 100-byte image and its 1-byte routing tag both enter the total.
//    Dropping the program would report 40 and pass. Omitting the framing would report 140.
Case("fallback bytes and framing are charged", () =>
{
    var hard = new HeldOutProgram("reconcile", 100, new Fallback(ImageBytes: 100, FramingBytes: 1), ObservationsMatch: true);
    var result = MilestoneAccounting.Evaluate(Of("fallback", 4, Ledger(), Receipt(), hard));
    return Expect(result, passed: false, baseline: 500, programs: 137, shared: 4, charged: 141, budget: 50, ratio: 500m / 141m, count: 3)
        ?? ExpectFindings(result, (Shortfall.Ratio, "fallback"));
});

// 7. A fallback is allowed. When the encoded programs compress well enough, the collection passes with it counted.
Case("collection can pass with a counted fallback", () =>
{
    var hard = new HeldOutProgram("reconcile", 100, new Fallback(ImageBytes: 100, FramingBytes: 1), ObservationsMatch: true);
    var result = MilestoneAccounting.Evaluate(Of("fallback-amortized", 4, Ledger(2000), Receipt(2000), hard));
    return Expect(result, passed: true, baseline: 4100, programs: 137, shared: 4, charged: 141, budget: 410, ratio: 4100m / 141m, count: 3)
        ?? ExpectFindings(result);
});

// 8. Size alone does not pass. The boundary collection from case 2 fails when one program's observations differ.
Case("behavior mismatch fails a collection within budget", () =>
{
    var result = MilestoneAccounting.Evaluate(Of("behavior", 4, Ledger(), Receipt(matches: false)));
    return Expect(result, passed: false, baseline: 400, programs: 36, shared: 4, charged: 40, budget: 40, ratio: 10m)
        ?? ExpectFindings(result, (Shortfall.Behavior, "receipt"));
});

// 9. Valid totals near long.MaxValue (9,223,372,036,854,775,807). The budget is 922,337,203,685,477,580 bytes.
//    One byte over must be a ratio failure. Multiplying the charged total by 10 overflows here instead.
Case("one byte over budget at long.MaxValue", () =>
{
    var large = new HeldOutProgram("large", long.MaxValue, new Encoded(922_337_203_685_477_581), ObservationsMatch: true);
    var result = MilestoneAccounting.Evaluate(new Collection("max-over", [large], []));
    return Expect(result, passed: false, baseline: long.MaxValue, programs: 922_337_203_685_477_581, shared: 0,
            charged: 922_337_203_685_477_581, budget: 922_337_203_685_477_580,
            ratio: 9_223_372_036_854_775_807m / 922_337_203_685_477_581m, count: 1)
        ?? ExpectFindings(result, (Shortfall.Ratio, "max-over"));
});

// 10. Exactly at that budget passes. This catches rounding the budget the wrong way.
Case("exactly at budget at long.MaxValue", () =>
{
    var large = new HeldOutProgram("large", long.MaxValue, new Encoded(922_337_203_685_477_580), ObservationsMatch: true);
    var result = MilestoneAccounting.Evaluate(new Collection("max-at", [large], []));
    return Expect(result, passed: true, baseline: long.MaxValue, programs: 922_337_203_685_477_580, shared: 0,
            charged: 922_337_203_685_477_580, budget: 922_337_203_685_477_580,
            ratio: 9_223_372_036_854_775_807m / 922_337_203_685_477_580m, count: 1)
        ?? ExpectFindings(result);
});

// 11. Malformed inputs are errors, not results.
Case("empty collection is rejected", () => ExpectThrows<ArgumentException>(() =>
    MilestoneAccounting.Evaluate(new Collection("empty", [], [Vocabulary(4)]))));
Case("duplicate program is rejected", () => ExpectThrows<ArgumentException>(() =>
    MilestoneAccounting.Evaluate(Of("duplicate", 4, Ledger(), Ledger()))));
Case("negative shared bytes are rejected", () => ExpectThrows<ArgumentOutOfRangeException>(() =>
    MilestoneAccounting.Evaluate(Of("negative", -1, Ledger(), Receipt()))));
Case("zero-byte encoded program is rejected", () => ExpectThrows<ArgumentOutOfRangeException>(() =>
    MilestoneAccounting.Evaluate(Of("zero", 4, new HeldOutProgram("empty-file", 200, new Encoded(0), true)))));

var failed = results.Count(result => result.Failure is not null);
foreach (var (name, failure) in results)
    Console.WriteLine(failure is null ? $"pass  {name}" : $"FAIL  {name}: {failure}");
Console.WriteLine(failed == 0
    ? $"milestone-accounting/v1 tested ({results.Count} cases passed)"
    : $"milestone-accounting/v1 failed ({failed} of {results.Count} cases)");
return failed == 0 ? 0 : 1;

void Case(string name, Func<string?> body)
{
    string? failure;
    try { failure = body(); }
    catch (Exception exception) { failure = $"unexpected {exception.GetType().Name}: {exception.Message}"; }
    results.Add((name, failure));
}

static string? Expect(Evaluation result, bool passed, long baseline, long programs, long shared, long charged,
    long budget, decimal? ratio, int count = 2)
{
    var mismatches = new List<string>();
    void Compare<T>(string field, T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) mismatches.Add($"{field} expected {expected}, got {actual}");
    }

    Compare("passed", passed, result.Passed);
    Compare("program count", count, result.ProgramCount);
    Compare("baseline bytes", baseline, result.BaselineBytes);
    Compare("program bytes", programs, result.ProgramBytes);
    Compare("shared bytes", shared, result.SharedBytes);
    Compare("charged bytes", charged, result.ChargedBytes);
    Compare("budget bytes", budget, result.BudgetBytes);
    Compare("ratio", ratio, result.Ratio);
    return mismatches.Count == 0 ? null : string.Join("; ", mismatches);
}

static string? ExpectFindings(Evaluation result, params (Shortfall Kind, string Subject)[] expected)
{
    var actual = result.Findings.Select(finding => (finding.Kind, finding.Subject)).ToArray();
    return actual.SequenceEqual(expected) ? null :
        $"findings expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]";
}

static string? ExpectThrows<TException>(Action action) where TException : Exception
{
    try { action(); }
    catch (TException) { return null; }
    return $"expected {typeof(TException).Name}";
}
