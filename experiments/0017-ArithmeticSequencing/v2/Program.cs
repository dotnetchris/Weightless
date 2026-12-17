using Weightless;
using static Weightless.GraphValidation;

const string Claim = "A/C agree for wrapping Int32. Checked arithmetic distinguishes three inputs by outcome and six more by fault operation.";
return Replay.Run(args, 2, Claim, _ => { }, Check);

static LabFinding Check(string _)
{
    const string parent = Replay.Lab + "/evidence-v1";
    var intervals = new[]
    {
        new { program = "A", check = "x + 3", inputs = Guard.OriginalAdd },
        new { program = "A", check = "2(x + 3)", inputs = Guard.OriginalMultiply },
        new { program = "A", check = "intersection", inputs = Guard.OriginalSuccess },
        new { program = "C", check = "2x", inputs = Guard.ReorderedMultiply },
        new { program = "C", check = "2x + 6", inputs = Guard.ReorderedAdd },
        new { program = "C", check = "intersection", inputs = Guard.ReorderedSuccess }
    };
    var boundaries = intervals.SelectMany(row => new[] { (long)row.inputs.Minimum, (long)row.inputs.Maximum }).ToArray();
    var inputs = ArithmeticFixtures.Inputs.Concat(boundaries
        .SelectMany(boundary => new[] { boundary - 1, boundary, boundary + 1 })
        .Where(x => x is >= int.MinValue and <= int.MaxValue).Select(x => (int)x)).Distinct().Order().ToArray();
    var rows = new List<GuardRow>();
    foreach (var policy in ArithmeticFixtures.Policies)
    {
        var fixtures = ArithmeticFixtures.Cases(policy);
        var a = Replay.ReopenSequence(parent, $"a-{policy.ToString().ToLowerInvariant()}.was", fixtures[0].Sequence);
        var c = Replay.ReopenSequence(parent, $"c-{policy.ToString().ToLowerInvariant()}.was", fixtures[2].Sequence);
        foreach (var input in inputs)
        {
            var expectedA = Outcome.Observe(() => fixtures[0].Reference(input));
            var expectedC = Outcome.Observe(() => fixtures[2].Reference(input));
            var actualA = a.Run(input);
            var actualC = c.Run(input);
            var modelA = policy == Overflow.Checked ? Guard.OriginalFault(input) : null;
            var modelC = policy == Overflow.Checked ? Guard.ReorderedFault(input) : null;
            Require(expectedA == actualA.Outcome && expectedC == actualC.Outcome
                && modelA?.ToString() == actualA.Fault?.Operation && modelC?.ToString() == actualC.Fault?.Operation,
                $"Reference, decoded program or interval model disagreed under {policy} at {input}.");
            var weakAdmits = Guard.Admits(policy, input, observeFaultOperation: false);
            var strongAdmits = Guard.Admits(policy, input, observeFaultOperation: true);
            rows.Add(new GuardRow(policy.ToString(), input, expectedA, expectedC, actualA, actualC, weakAdmits, strongAdmits,
                (weakAdmits ? c : a).Run(input), (strongAdmits ? c : a).Run(input)));
        }
    }

    // Between consecutive cuts the success tests and first failing operation are constant.
    var cutpoints = intervals.SelectMany(row => new[] { (long)row.inputs.Minimum, (long)row.inputs.Maximum + 1 })
        .Append(int.MinValue).Append((long)int.MaxValue + 1).Distinct().Order().ToArray();
    var bands = cutpoints.Zip(cutpoints.Skip(1)).Select(pair =>
    {
        var interval = new Interval((int)pair.First, (int)(pair.Second - 1));
        var aFault = Guard.OriginalFault(interval.Minimum);
        var cFault = Guard.ReorderedFault(interval.Minimum);
        return new
        {
            interval, aFault = aFault?.ToString(), cFault = cFault?.ToString(),
            weakAdmits = Guard.Admits(Overflow.Checked, interval.Minimum, false),
            strongAdmits = Guard.Admits(Overflow.Checked, interval.Minimum, true)
        };
    }).ToArray();
    var checkedRows = rows.Where(row => row.Policy == nameof(Overflow.Checked)).ToArray();
    var weakDifferences = checkedRows.Where(row => !row.OutcomeEqual).Select(row => row.Input).ToArray();
    var newFaultDifferences = checkedRows.Where(row => row.OutcomeEqual && !row.FaultEqual).Select(row => row.Input).ToArray();
    var firstWeakViolation = rows.FirstOrDefault(row => row.WeakSelected.Outcome != row.A.Outcome);
    var firstStrongViolation = rows.FirstOrDefault(row => row.StrongSelected.Outcome != row.A.Outcome
        || row.StrongSelected.Fault?.Operation != row.A.Fault?.Operation);
    var weakRefusals = bands.Where(row => !row.weakAdmits).Sum(row => row.interval.Count);
    var strongRefusals = bands.Where(row => !row.strongAdmits).Sum(row => row.interval.Count);
    var firstWrappingDifference = rows.FirstOrDefault(row => row.Policy == nameof(Overflow.Wrapping) && !row.OutcomeEqual);
    var predictionsHold =
        weakDifferences.SequenceEqual([-1_073_741_827, -1_073_741_826, -1_073_741_825])
        && newFaultDifferences.SequenceEqual([1_073_741_821, 1_073_741_822, 1_073_741_823, 2_147_483_645, 2_147_483_646, 2_147_483_647])
        && weakRefusals == 3 && strongRefusals == 9 && firstWrappingDifference is null
        && rows.All(row => row.WeakAdmits == row.OutcomeEqual && row.StrongAdmits == (row.OutcomeEqual && row.FaultEqual));
    var firstWeakAdmissionWithOtherFault = rows.FirstOrDefault(row =>
        row.WeakAdmits && row.A.Fault?.Operation != row.WeakSelected.Fault?.Operation);
    var checkPassed = firstWeakViolation is null && firstStrongViolation is null;
    var aImage = Replay.ImageAt(parent, "a-checked.was");
    var cImage = Replay.ImageAt(parent, "c-checked.was");
    var guardSourceBytes = checked((int)new FileInfo(Replay.Lab + "/v2/Guard.cs").Length);
    const long Int32Count = 1L << 32;
    return new LabFinding(Claim, !checkPassed ? "failed" : predictionsHold ? "tested" : "refuted", checkPassed, new
    {
        parentRoute = "arithmetic-sequencing/v1", freshProcess = true,
        observation = Replay.Observation,
        strongerObservation = "Also observe the stable operation name at a fault. The step number and operands remain diagnostic.",
        proof = new
        {
            wrapping = "Both expressions equal 2x + 6 in Z/(2^32).",
            checkedArithmetic = "Use unbounded signed integers for each intermediate. A step succeeds exactly when its value fits in Int32. Intersect the input intervals in execution order.",
            assumptions = "One Int32 argument, the declared policy applied at each step, deterministic operations, and no effects. Shared checked successes compute the same integer result."
        },
        intervals, checkedBands = bands, weakDifferences, newFaultDifferences,
        admissions = new[]
        {
            new { policy = "Wrapping", contract = "Either", admitted = Int32Count, refused = 0L },
            new { policy = "Checked", contract = "Outcome", admitted = Int32Count - weakRefusals, refused = weakRefusals },
            new { policy = "Checked", contract = "Outcome and operation", admitted = Int32Count - strongRefusals, refused = strongRefusals }
        },
        firstWeakViolation, firstStrongViolation, firstWeakAdmissionWithOtherFault, firstWrappingDifference,
        decisionRows = checkedRows.Where(row => row.Input is >= -1_073_741_828 and <= -1_073_741_824
            or >= 1_073_741_820 and <= 1_073_741_824 or >= int.MaxValue - 3),
        observations = rows,
        sizeAccounting = new
        {
            commonHost = Replay.Host + " Both sides also use the WAS v1 evaluator.",
            aImage, cImage, guardSourceBytes,
            imageOnly = new SizeComparison(aImage.Bytes, aImage.Bytes + cImage.Bytes),
            withSupport = new SizeComparison(aImage.Bytes, aImage.Bytes + cImage.Bytes + guardSourceBytes)
        }
    });
}

internal sealed record GuardRow(string Policy, int Input, Outcome ExpectedA, Outcome ExpectedC, Execution A, Execution C,
    bool WeakAdmits, bool StrongAdmits, Execution WeakSelected, Execution StrongSelected)
{
    public bool OutcomeEqual => A.Outcome == C.Outcome;
    public bool FaultEqual => A.Fault?.Operation == C.Fault?.Operation;
}
