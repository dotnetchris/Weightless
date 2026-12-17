using Weightless;
using static Weightless.GraphValidation;

const string Claim = "Widening preserves the four-repeat outcome. A guarded fallback can also preserve the stepwise fault operation.";
return Replay.Run(args, 4, Claim, Save, Check);

static string ParentImage(Overflow policy) => $"alternating-4-{policy.ToString().ToLowerInvariant()}.repeat.war";
static string ImageName(Overflow policy, AffineMode mode) => $"{policy.ToString().ToLowerInvariant()}-{mode.ToString().ToLowerInvariant()}.waf";

static void Save(string directory)
{
    var bounds = Prefixes()[^1];
    foreach (var policy in ArithmeticFixtures.Policies)
    {
        Write(new AffineImage(policy, AffineMode.Direct, 16, 90));
        Write(new AffineImage(policy, AffineMode.Widened, 16, 90));
        if (policy == Overflow.Checked)
        {
            var fallback = RepeatCodec.Decode(File.ReadAllBytes(Path.Combine(Replay.Lab, "evidence-v3", ParentImage(policy))));
            Write(new AffineImage(policy, AffineMode.Guarded, 16, 90, new AffineGuard(bounds.Minimum, bounds.Maximum, fallback)));
        }
    }

    void Write(AffineImage image) =>
        File.WriteAllBytes(Path.Combine(directory, ImageName(image.Policy, image.Mode)), DerivedCodec.Encode(image));
}

static LabFinding Check(string directory)
{
    const string parent = Replay.Lab + "/evidence-v3";
    var prefixes = Prefixes();
    var final = prefixes[^1];
    var minimum = prefixes.Max(prefix => prefix.Minimum);
    var maximum = prefixes.Min(prefix => prefix.Maximum);
    Require((minimum, maximum) == (final.Minimum, final.Maximum),
        "The narrowed final result does not imply stepwise success for this sequence.");
    var directProduct = Prefix(1, Arithmetic.Multiply, 16, 0);
    var directMinimum = Math.Max(final.Minimum, directProduct.Minimum);
    var directMaximum = Math.Min(final.Maximum, directProduct.Maximum);
    int[] decisiveInputs = [-134_217_729, 5, 134_217_723, int.MaxValue];
    var witnesses = prefixes.Append(directProduct).SelectMany(row => new[] { (long)row.Minimum, (long)row.Maximum })
        .SelectMany(x => new[] { x - 1, x, x + 1 }).Where(x => x is >= int.MinValue and <= int.MaxValue).Select(x => (int)x);
    var inputs = decisiveInputs.Concat(ArithmeticFixtures.Inputs)
        .Concat(Enumerable.Range(minimum, directMinimum - minimum)).Concat(witnesses).Distinct().ToArray();
    var rows = new List<AffineRow>();
    var variants = new List<object>();
    var baseline = new Dictionary<Overflow, Image>();
    var candidates = new Dictionary<(Overflow, AffineMode), Image>();

    foreach (var policy in ArithmeticFixtures.Policies)
    {
        var originalName = ParentImage(policy);
        var originalBytes = File.ReadAllBytes(Path.Combine(parent, originalName));
        var repeat = RepeatCodec.Decode(originalBytes);
        var original = repeat.Expand();
        var body = ArithmeticFixtures.Cases(policy)[0].Sequence.Operations;
        Require(repeat.Repeated && repeat.Copies == 4 && repeat.Body.SequenceEqual(body), "Unexpected parent repeat body.");
        Replay.RequireSequence(new Sequence(policy, [.. body, .. body, .. body, .. body]), original, originalName);
        baseline.Add(policy, Replay.ImageAt(parent, originalName));

        AffineMode[] modes = policy == Overflow.Checked
            ? [AffineMode.Direct, AffineMode.Widened, AffineMode.Guarded] : [AffineMode.Direct, AffineMode.Widened];
        foreach (var mode in modes)
        {
            var name = ImageName(policy, mode);
            var bytes = File.ReadAllBytes(Path.Combine(directory, name));
            var decoded = DerivedCodec.Decode(bytes);
            Require(decoded.Mode == mode && decoded.Policy == policy && decoded.Factor == 16 && decoded.Offset == 90
                && bytes.AsSpan().SequenceEqual(DerivedCodec.Encode(decoded)), $"Changed affine image {name}.");
            if (mode == AffineMode.Guarded)
            {
                Require(decoded.Guard is { } guard && (guard.Minimum, guard.Maximum) == (minimum, maximum)
                    && originalBytes.AsSpan().SequenceEqual(RepeatCodec.Encode(guard.Fallback)), "Changed guard or fallback.");
            }
            var image = Replay.ImageAt(directory, name);
            candidates.Add((policy, mode), image);
            var comparisons = inputs.Select(input =>
            {
                var expectedOriginal = Outcome.Observe(() => Stepwise(policy, input));
                var actualOriginal = original.Run(input);
                var expectedFault = policy == Overflow.Checked
                    ? prefixes.FirstOrDefault(prefix => input < prefix.Minimum || input > prefix.Maximum) : null;
                var expectedCandidate = Outcome.Observe(() => Reference(policy, mode, input));
                var actual = decoded.Run(input);
                Require(actualOriginal.Outcome == expectedOriginal && actualOriginal.Fault?.Number == expectedFault?.Step
                    && actualOriginal.Fault?.Operation == expectedFault?.Operation && actual.Outcome == expectedCandidate,
                    $"Reference or prefix mismatch for {name} at {input}.");
                return new AffineRow(policy.ToString(), mode.ToString(), input, name, originalName, expectedOriginal,
                    actualOriginal.Outcome, actualOriginal.Fault, expectedCandidate, actual);
            }).ToArray();
            rows.AddRange(comparisons);
            variants.Add(new
            {
                policy = policy.ToString(), mode = mode.ToString(), image,
                firstOutcomeDifference = comparisons.FirstOrDefault(row => !row.OutcomeEqual),
                firstFaultDifference = comparisons.FirstOrDefault(row => row.OutcomeEqual && !row.FaultEqual)
            });
        }
    }

    var direct = rows.Single(row => row.Policy == "Checked" && row.Mode == "Direct" && row.Input == -134_217_729);
    var late = rows.Single(row => row.Policy == "Checked" && row.Mode == "Guarded" && row.Input == 134_217_723);
    Require(direct.Original.Value == -2_147_483_574 && direct.Actual is { FaultOperation: "Multiply", FaultStep: 1 },
        "The direct checked control failed to expose the expected overflow.");
    Require(late.Actual is { Path: "Fallback", FaultOperation: "Multiply", FaultStep: 8 }, "The guard lost the late fault.");
    Require(rows.Where(row => row.Policy == "Wrapping" || row.Mode != "Direct").All(row => row.OutcomeEqual)
        && rows.Where(row => row.Mode == "Guarded").All(row => row.FaultEqual && row.OriginalFault?.Number == row.Actual.FaultStep),
        "The widened outcome or guarded fault did not agree.");
    var widenedChecked = rows.Where(row => row.Policy == "Checked" && row.Mode == "Widened");
    Require(widenedChecked.Any(row => row.OutcomeEqual && !row.FaultEqual), "The narrowing fault control did not distinguish operations.");

    var guardedBytes = File.ReadAllBytes(Path.Combine(directory, ImageName(Overflow.Checked, AffineMode.Guarded)));
    var rejections = new[]
    {
        Reject("unknown-mode", [.. guardedBytes[..5], 0x7F, .. guardedBytes[6..]]),
        Reject("truncated-bounds", guardedBytes[..12]),
        Reject("truncated-fallback", guardedBytes[..^1]),
        Reject("missing-fallback", guardedBytes[..19]),
        Reject("trailing-byte", [.. guardedBytes, 0])
    };
    Require(rejections.All(row => row.Rejected), "The WAF decoder accepted a malformed image.");
    var sourceBytes = checked((int)new FileInfo(Replay.Lab + "/v4/DerivedCodec.cs").Length);
    var baselineBytes = baseline.Values.Sum(image => image.Bytes);
    var wrappingBytes = candidates[(Overflow.Wrapping, AffineMode.Direct)].Bytes;
    var widenedBytes = candidates[(Overflow.Checked, AffineMode.Widened)].Bytes;
    var guardedImageBytes = candidates[(Overflow.Checked, AffineMode.Guarded)].Bytes;
    var guardedFallbackBytes = baseline[Overflow.Checked].Bytes;
    var fastPathCount = (long)maximum - minimum + 1;
    return new LabFinding(Claim, "tested", true, new
    {
        parentRoute = "arithmetic-sequencing/v3", freshProcess = true, observation = Replay.Observation,
        strongerObservation = "Also observe the faulting operation. The fallback preserves the original step number as well.",
        proof = new
        {
            wrapping = "In Z/(2^32), four applications of 2x + 6 give 16x + 90.",
            checkedArithmetic = "Over the integers, evaluate both affine prefixes of each repetition, requiring every value to fit Int32. The intersection equals the interval of the final Multiply. Int64 can represent 16x + 90 for every Int32 x.",
            guard = "Use the widened expression throughout the checked success interval. Execute the original WAR image everywhere else.",
            assumptions = "Exactly four copies of the fixed body, no effects, and the stated checked or wrapping policy."
        },
        prefixes,
        successIntervals = new[]
        {
            new { method = "Stepwise or widened", minimum, maximum },
            new { method = "Direct checked", minimum = directMinimum, maximum = directMaximum }
        },
        guardAdmissions = new { fastPathCount, fallbackCount = (1L << 32) - fastPathCount },
        directCounterexample = direct, directVerdict = "refuted", lateCheckedFault = late,
        variants, decisionRows = rows.Where(row => decisiveInputs.Contains(row.Input)),
        observations = rows, rejections,
        sizeAccounting = new
        {
            commonHost = Replay.Host + " Both sides also use WAS and WAR.",
            sourceBytes, wrappingBytes, widenedBytes, guardedImageBytes, guardedFallbackBytes,
            guardAndFallbackOverhead = guardedImageBytes - widenedBytes,
            outcomeOnly = new SizeComparison(baselineBytes, wrappingBytes + widenedBytes),
            outcomeWithSupport = new SizeComparison(baselineBytes, wrappingBytes + widenedBytes + sourceBytes),
            withFaultOperation = new SizeComparison(baselineBytes, wrappingBytes + guardedImageBytes),
            faultOperationWithSupport = new SizeComparison(baselineBytes, wrappingBytes + guardedImageBytes + sourceBytes)
        }
    });

    static Rejection Reject(string probe, byte[] bytes) => Replay.Reject(probe, bytes, wire => DerivedCodec.Decode(wire));
}

static PrefixBound[] Prefixes()
{
    var prefixes = new List<PrefixBound>();
    var factor = 1;
    var offset = 0;
    for (var copy = 0; copy < 4; copy++)
    {
        offset += 3;
        prefixes.Add(Prefix(2 * copy + 1, Arithmetic.Add, factor, offset));
        factor *= 2;
        offset *= 2;
        prefixes.Add(Prefix(2 * copy + 2, Arithmetic.Multiply, factor, offset));
    }
    return prefixes.ToArray();
}

static PrefixBound Prefix(int step, Arithmetic operation, int factor, int offset)
{
    var minimum = -FloorDivide((long)offset - int.MinValue, factor);
    var maximum = FloorDivide((long)int.MaxValue - offset, factor);
    return new PrefixBound(step, operation.ToString(), factor, offset,
        (int)Math.Max(int.MinValue, minimum), (int)Math.Min(int.MaxValue, maximum));
}

static long FloorDivide(long numerator, int divisor)
{
    var quotient = Math.DivRem(numerator, divisor, out var remainder);
    return remainder < 0 ? quotient - 1 : quotient;
}

static int Stepwise(Overflow policy, int input)
{
    for (var copy = 0; copy < 4; copy++)
        input = policy == Overflow.Checked ? checked((input + 3) * 2) : unchecked((input + 3) * 2);
    return input;
}

static int Reference(Overflow policy, AffineMode mode, int input)
{
    if (policy == Overflow.Wrapping)
        return unchecked(16 * input + 90);
    return mode switch
    {
        AffineMode.Direct => checked(16 * input + 90),
        AffineMode.Widened => checked((int)(16L * input + 90)),
        _ => Stepwise(policy, input)
    };
}

internal sealed record PrefixBound(int Step, string Operation, int Factor, int Offset, int Minimum, int Maximum);
internal sealed record AffineRow(string Policy, string Mode, int Input, string Image, string OriginalImage,
    Outcome OriginalExpected, Outcome Original, Step? OriginalFault, Outcome Expected, AffineExecution Actual)
{
    public string? OriginalFaultOperation => OriginalFault?.Operation;
    public bool OutcomeEqual => Original == Actual.Outcome;
    public bool FaultEqual => OriginalFaultOperation == Actual.FaultOperation;
}
