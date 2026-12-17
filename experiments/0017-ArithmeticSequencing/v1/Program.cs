using Weightless;
using static Weightless.GraphValidation;

const string Claim = "An operation inventory with operands and multiplicities suffices to recover the caller observations of A and B.";
return Replay.Run(args, 1, Claim, Save, Check);

static string Name(string program, Overflow policy) => $"{program.ToLowerInvariant()}-{policy.ToString().ToLowerInvariant()}";

static Sequence InventoryOrder(Sequence sequence) =>
    sequence with { Operations = sequence.Operations.OrderBy(operation => operation.Code).ThenBy(operation => operation.Operand).ToArray() };

static void Save(string directory)
{
    foreach (var policy in ArithmeticFixtures.Policies)
    {
        var cases = ArithmeticFixtures.Cases(policy);
        foreach (var fixture in cases)
        {
            var name = Name(fixture.Name, policy);
            File.WriteAllBytes(Path.Combine(directory, name + ".was"), SequenceCodec.Encode(fixture.Sequence));
            GraphComparator.Save(directory, name, fixture.Sequence);
        }
        File.WriteAllBytes(Path.Combine(directory, Name("regrouped", policy) + ".was"),
            SequenceCodec.Encode(InventoryOrder(cases[1].Sequence)));
    }
}

static LabFinding Check(string directory)
{
    var observations = new List<ReplayRow>();
    var comparisons = new List<PairRow>();
    var controls = new List<object>();
    var sizes = new List<ImageRow>();

    foreach (var policy in ArithmeticFixtures.Policies)
    {
        var cases = ArithmeticFixtures.Cases(policy);
        var policyName = policy.ToString();
        var ordered = new Dictionary<string, Sequence>();

        foreach (var fixture in cases)
        {
            var name = Name(fixture.Name, policy);
            var image = name + ".was";
            var decoded = Replay.ReopenSequence(directory, image, fixture.Sequence);
            ordered.Add(fixture.Name, decoded);
            var graphs = GraphComparator.Reopen(directory, name, fixture.Sequence);

            IEnumerable<int> inputs = fixture.Name.StartsWith("add-", StringComparison.Ordinal) ? [5, 0, -1] : ArithmeticFixtures.Inputs;
            foreach (var input in inputs)
            {
                var expected = Outcome.Observe(() => fixture.Reference(input));
                var first = Outcome.Observe(() => fixture.First(input));
                var actual = decoded.Run(input);
                var packed = GraphComparator.Observe(graphs.Packed, input);
                var run = GraphComparator.Observe(graphs.Run, input);
                var expectedFaultStep = expected.ExceptionType is null ? (int?)null : first.ExceptionType is null ? 2 : 1;
                observations.Add(new ReplayRow(fixture.Name, policyName, input, image, expected, first, expectedFaultStep,
                    actual, packed, run));
            }
            if (fixture.Name.StartsWith("add-", StringComparison.Ordinal))
                continue;
            var packedImage = Replay.ImageAt(directory, name + ".packed.wlp");
            var runImage = Replay.ImageAt(directory, name + ".run.wlp");
            var baseline = packedImage.Bytes <= runImage.Bytes ? packedImage : runImage;
            var candidate = Replay.ImageAt(directory, image);
            sizes.Add(new ImageRow(fixture.Name, policyName, baseline, candidate, packedImage.Bytes, runImage.Bytes,
                new SizeComparison(baseline.Bytes, candidate.Bytes)));
        }

        foreach (var input in ArithmeticFixtures.Inputs)
        {
            AddPair("A", "B", input);
            AddPair("A", "C", input);
        }
        foreach (var input in new[] { 5, 0, -1 })
            AddPair("add-forward", "add-reversed", input);

        var a = ordered["A"];
        var b = ordered["B"];
        var regroupedImage = Name("regrouped", policy) + ".was";
        var regrouped = Replay.ReopenSequence(directory, regroupedImage, InventoryOrder(b));
        var collision = SequenceCodec.Encode(InventoryOrder(a)).AsSpan().SequenceEqual(SequenceCodec.Encode(regrouped));
        var differentOrder = !SequenceCodec.Encode(a).AsSpan().SequenceEqual(SequenceCodec.Encode(b));
        var expectedB = Outcome.Observe(() => cases[1].Reference(5));
        var actualB = b.Run(5);
        var regroupedB = regrouped.Run(5);
        Require(collision && differentOrder && a.Run(5).Outcome.Value == 16 && expectedB.Value == 13
            && actualB.Outcome == expectedB && regroupedB.Outcome.Value == 16,
            $"The inventory control did not expose the predicted collision under {policy}.");
        var addControls = comparisons.Where(row => row.Policy == policyName && row.Left == "add-forward");
        Require(addControls.All(row => row.CallerEqual) && addControls.First().FirstTraceDifference == 1,
            $"The Add-only control did not produce equal returns with a changed trace under {policy}.");
        controls.Add(new
        {
            policy = policyName, input = 5, collision, differentOrder, image = Replay.ImageAt(directory, regroupedImage),
            expectedB, actualB, regroupedB, a = a.Run(5), callerEqual = false
        });

        void AddPair(string left, string right, int input)
        {
            var first = ordered[left].Run(input);
            var second = ordered[right].Run(input);
            var traceDifference = FirstTraceDifference(first.Trace, second.Trace);
            comparisons.Add(new PairRow(left, right, policyName, input, first.Outcome, second.Outcome,
                traceDifference, first.Fault?.Operation, second.Fault?.Operation));
        }
    }

    var rejections = ProbeEncoding();
    Require(rejections.All(probe => probe.Rejected), "The WAS decoder accepted malformed evidence.");
    var firstFailure = observations.FirstOrDefault(row => !row.Match);
    var firstDisagreements = comparisons.GroupBy(row => new { row.Policy, row.Left, row.Right }).Select(group => new
    {
        group.Key.Policy, group.Key.Left, group.Key.Right,
        firstCallerDifference = group.FirstOrDefault(row => !row.CallerEqual),
        firstDiagnosticDifference = group.FirstOrDefault(row => row.FirstTraceDifference is not null)
    }).ToArray();
    var comparatorBytes = sizes.Sum(row => row.Baseline.Bytes);
    var imageBytes = sizes.Sum(row => row.Candidate.Bytes);
    var supportBytes = Replay.SequenceSupportBytes;
    return new LabFinding(Claim, firstFailure is null ? "refuted" : "failed", firstFailure is null, new
    {
        startRevision = Replay.Parent, parentRoute = "capacity/v3", observation = Replay.Observation,
        freshProcess = true, orderedCodecVerdict = firstFailure is null ? "tested" : "failed",
        inventoryControls = controls, firstDisagreements, firstFailure, rejections,
        decisionRows = comparisons.Where(row => row.Input == 5 || row.Right == "C" &&
            row.Policy == nameof(Overflow.Checked) && row.Input is -1_073_741_827 or 1_073_741_821),
        replayRows = observations.Where(row => row.Input == 5),
        observations, comparisons, images = sizes,
        sizeAccounting = new
        {
            commonHost = Replay.Host, deployedPrograms = sizes.Count, supportBytes,
            support = "SequenceCodec.cs bytes, charged once when supplying the added decoder and evaluator as source.",
            imageOnly = new SizeComparison(comparatorBytes, imageBytes),
            withSupport = new SizeComparison(comparatorBytes, imageBytes + supportBytes)
        }
    });
}

static int? FirstTraceDifference(Step[] left, Step[] right)
{
    for (var index = 0; index < Math.Max(left.Length, right.Length); index++)
        if (left.ElementAtOrDefault(index) != right.ElementAtOrDefault(index))
            return index + 1;
    return null;
}

static Rejection[] ProbeEncoding()
{
    var signed = new Sequence(Overflow.Wrapping,
        [new(Arithmetic.Add, int.MinValue), new(Arithmetic.Multiply, int.MaxValue), new(Arithmetic.Add, -1), new(Arithmetic.Multiply, 0)]);
    Replay.RequireSequence(signed, SequenceCodec.Decode(SequenceCodec.Encode(signed)), "signed operand limits");
    var empty = new Sequence(Overflow.Checked, []);
    Replay.RequireSequence(empty, SequenceCodec.Decode(SequenceCodec.Encode(empty)), "empty sequence");

    var valid = SequenceCodec.Encode(ArithmeticFixtures.Cases(Overflow.Wrapping)[0].Sequence);
    var truncated = Enumerable.Range(0, valid.Length).Select(length => Reject($"truncated-at-{length}", valid[..length]));
    return
    [
        .. truncated,
        Reject("unknown-policy", [.. valid[..4], 2, .. valid[5..]]),
        Reject("unknown-operation", [.. valid[..6], 0x7F, .. valid[7..]]),
        Reject("oversize-count", [.. valid[..5], 0x81, 0x20, .. valid[6..]]),
        Reject("overlong-count", [.. valid[..5], 0x82, 0, .. valid[6..]]),
        Reject("overlong-operand", [.. valid[..7], 0x86, 0, .. valid[8..]]),
        Reject("out-of-range-operand", [.. valid[..7], 0x80, 0x80, 0x80, 0x80, 0x10, .. valid[8..]]),
        Reject("trailing-byte", [.. valid, 0])
    ];

    static Rejection Reject(string probe, byte[] bytes) => Replay.Reject(probe, bytes, wire => SequenceCodec.Decode(wire));
}

internal sealed record ReplayRow(string Program, string Policy, int Input, string Image, Outcome Expected,
    Outcome ExpectedFirstStep, int? ExpectedFaultStep, Execution Actual, Outcome Packed, Outcome Run)
{
    public bool Match => Expected == Actual.Outcome && Expected == Packed && Expected == Run
        && ExpectedFirstStep == Actual.Trace[0].Result && ExpectedFaultStep == Actual.Fault?.Number;
}

internal sealed record PairRow(string Left, string Right, string Policy, int Input, Outcome LeftOutcome,
    Outcome RightOutcome, int? FirstTraceDifference, string? LeftFault, string? RightFault)
{
    public bool CallerEqual => LeftOutcome == RightOutcome;
}

internal sealed record ImageRow(string Program, string Policy, Image Baseline, Image Candidate,
    int PackedBytes, int RunBytes, SizeComparison Comparison);
