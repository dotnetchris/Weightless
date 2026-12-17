using Weightless;
using static Weightless.GraphValidation;

const string Claim = "Shifting five units before the multiply preserves every checked outcome of four repeats using WAS alone. Four inputs distinguish the fault operation.";
return Replay.Run(args, 5, Claim, Save, Check);

static IEnumerable<(string Name, Sequence Program, Func<int, int> Reference)> Cases()
{
    Operation scale = new(Arithmetic.Multiply, 16);
    Operation offset = new(Arithmetic.Add, 90);
    yield return ("direct-wrapping.was", new(Overflow.Wrapping, [scale, offset]), x => unchecked(16 * x + 90));
    yield return ("direct-checked.was", new(Overflow.Checked, [scale, offset]), x => checked(16 * x + 90));
    foreach (var k in new[] { 4, 5, 6 })
    {
        var program = new Sequence(Overflow.Checked, [new(Arithmetic.Add, k), scale, new(Arithmetic.Add, 90 - 16 * k)]);
        yield return ($"shift-{k}.was", program, x => checked((x + k) * 16 + (90 - 16 * k)));
    }
}

static void Save(string directory)
{
    foreach (var (name, program, _) in Cases())
        File.WriteAllBytes(Path.Combine(directory, name), SequenceCodec.Encode(program));
}

static LabFinding Check(string directory)
{
    var rows = new List<Comparison>();
    var images = new List<Image>();
    var parents = new Dictionary<Overflow, Image>();
    var differences = new List<object>();
    foreach (var (name, program, reference) in Cases())
    {
        var policy = program.Policy;
        var candidate = Replay.ReopenSequence(directory, name, program);
        images.Add(Replay.ImageAt(directory, name));
        const string parent = Replay.Lab + "/evidence-v3";
        var wire = $"alternating-4-{policy.ToString().ToLowerInvariant()}.repeat.war";
        var original = RepeatCodec.Decode(File.ReadAllBytes(Path.Combine(parent, wire))).Expand();
        var body = ArithmeticFixtures.Cases(policy)[0].Sequence.Operations;
        Replay.RequireSequence(new Sequence(policy, [.. body, .. body, .. body, .. body]), original, wire);
        parents[policy] = Replay.ImageAt(parent, wire);

        // Each cut starts an interval with constant success/fault status for every prefix.
        var cuts = Cuts(original).Concat(Cuts(candidate)).Distinct().Order().ToArray();
        var inputs = cuts.SelectMany(x => new[] { x - 1, x, x + 1 })
            .Where(x => x is >= int.MinValue and <= int.MaxValue).Select(x => (int)x)
            .Concat(ArithmeticFixtures.Inputs).Concat(Enumerable.Range(-134_217_733, 5)).Distinct().Order();
        var probes = new Dictionary<int, Comparison>();
        foreach (var input in inputs)
        {
            string? current = null;
            var expected = Outcome.Observe(() =>
            {
                var x = input;
                for (var i = 0; i < 4; i++)
                {
                    current = "Add";
                    x = policy == Overflow.Checked ? checked(x + 3) : unchecked(x + 3);
                    current = "Multiply";
                    x = policy == Overflow.Checked ? checked(x * 2) : unchecked(x * 2);
                }
                current = null;
                return x;
            });
            var actual = original.Run(input);
            var replacement = candidate.Run(input);
            var expectedReplacement = Outcome.Observe(() => reference(input));
            Require(actual.Outcome == expected && actual.Fault?.Operation == current && replacement.Outcome == expectedReplacement,
                $"A decoded image disagreed with C# for {name} at {input}.");
            if (name == "shift-5.was" && expectedReplacement.ExceptionType is not null)
            {
                // A representable multiple of 16 always has room for the final +10.
                var expectedFault = input > int.MaxValue - 5 ? "Add" : "Multiply";
                Require(replacement.Fault?.Operation == expectedFault, $"Incorrect shifted fault at {input}.");
            }
            var row = new Comparison(name, input, expected, actual.Outcome, expectedReplacement, replacement.Outcome,
                actual.Fault?.Operation, replacement.Fault?.Operation);
            probes.Add(input, row);
            rows.Add(row);
        }

        var bands = cuts.Zip(cuts.Skip(1), (lo, hi) => new
        {
            first = (int)lo, last = (int)(hi - 1), count = hi - lo, row = probes[(int)lo]
        });
        var mismatch = bands.Where(b => !b.row.SameOutcome || !b.row.SameOperation).ToArray();
        var outcomes = mismatch.Where(b => !b.row.SameOutcome).Sum(b => b.count);
        var faultsOnly = mismatch.Where(b => b.row.SameOutcome).Sum(b => b.count);
        differences.Add(new { name, outcomes, faultsOnly, mismatch });
        var predicted = name switch { "direct-checked.was" => 5, "shift-4.was" or "shift-6.was" => 1, _ => 0 };
        Require(outcomes == predicted, $"Unexpected outcome mismatch count for {name}.");
        if (name == "shift-5.was")
            Require(faultsOnly == 4 && probes.Values.Where(r => !r.SameOperation).Select(r => r.Input)
                .SequenceEqual([536_870_907, 1_073_741_820, int.MaxValue - 4, int.MaxValue - 3]),
                "The four named-fault witnesses changed.");
    }

    Require(!rows.Single(r => r.Image == "shift-4.was" && r.Input == -134_217_733).SameOutcome
        && !rows.Single(r => r.Image == "shift-6.was" && r.Input == 134_217_722).SameOutcome,
        "The neighboring shifts must lose opposite endpoints.");
    var wrapping = images.Single(i => i.Name == "direct-wrapping.was");
    var shifted = images.Single(i => i.Name == "shift-5.was");
    var baseline = parents.Values.Sum(i => i.Bytes);
    return new LabFinding(Claim, "tested", true, new
    {
        parentRoute = "arithmetic-sequencing/v4", freshProcess = true, observation = Replay.Observation,
        strongerObservation = "Also observe the operation at the first fault.",
        proof = new
        {
            assumptions = "Pure Int32 accumulator, four fixed repeats, positive prefix slopes and one policy per program.",
            identity = "Every final expression is 16x + 90 over the integers and modulo 2^32.",
            checkedArithmetic = "Intersect every affine prefix with the Int32 range. Between successive cuts the first failing operation is constant. Shared successes have identical final coefficients.",
            shift = "The original successful endpoints require x + k to fit [-134217728, 134217727] before multiplying by 16. The lower endpoint requires k >= 5 and the upper requires k <= 5."
        },
        parents = parents.Values, images, differences,
        decisionRows = rows.Where(r => r.Image switch
        {
            "shift-4.was" or "shift-6.was" => !r.SameOutcome,
            "shift-5.was" => !r.SameOperation || r.Input is -134_217_733 or -134_217_729 or 134_217_722,
            _ => r.Input == -134_217_729
        }),
        observations = rows,
        sizeAccounting = new
        {
            commonHost = ".NET 10 with WAS and WAR. Select one image per policy at build time. No new decoder, guard or manifest.",
            addedSupportBytes = 0,
            selections = new[]
            {
                new { contract = "Outcome", wrapping = wrapping.Name, checkedImage = shifted.Name,
                    comparison = new SizeComparison(baseline, wrapping.Bytes + shifted.Bytes) },
                new { contract = "Outcome and operation", wrapping = wrapping.Name, checkedImage = parents[Overflow.Checked].Name,
                    comparison = new SizeComparison(baseline, wrapping.Bytes + parents[Overflow.Checked].Bytes) }
            }
        }
    });
}

// For each integer prefix ax+b with a>0, the lower bound rounds up and the upper rounds down.
// All offsets here fit Int32, so truncation toward zero gives both bounds exactly.
static IEnumerable<long> Cuts(Sequence program)
{
    yield return int.MinValue;
    yield return (long)int.MaxValue + 1;
    long a = 1, b = 0;
    foreach (var op in program.Operations)
    {
        if (op.Code == Arithmetic.Add)
            b += op.Operand;
        else
        {
            a *= op.Operand;
            b *= op.Operand;
        }
        Require(a > 0 && b is >= int.MinValue and <= int.MaxValue, "Unsupported affine prefix.");
        if (program.Policy == Overflow.Checked)
        {
            yield return Math.Max(int.MinValue, (int.MinValue - b) / a);
            yield return Math.Min(int.MaxValue, (int.MaxValue - b) / a) + 1;
        }
    }
    Require(a == 16 && b == 90, "Wrong final coefficients.");
}

internal sealed record Comparison(string Image, int Input, Outcome Expected, Outcome Original, Outcome CandidateExpected,
    Outcome Candidate, string? OriginalFault, string? CandidateFault)
{
    public bool SameOutcome => Original == Candidate;
    public bool SameOperation => OriginalFault == CandidateFault;
}
