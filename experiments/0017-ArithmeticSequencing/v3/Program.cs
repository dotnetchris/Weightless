using Weightless;
using static Weightless.GraphValidation;

const string Claim = "Storing one ordered body recovers repetition. Regrouping the same operations changes the result.";
return Replay.Run(args, 3, Claim, Save, Check);

static IEnumerable<RepeatCase> Cases()
{
    Operation[] body = [new(Arithmetic.Add, 3), new(Arithmetic.Multiply, 2)];
    Operation[] addOnly = [new(Arithmetic.Add, 3)];
    foreach (var policy in ArithmeticFixtures.Policies)
    {
        foreach (var count in new[] { 0, 1, 2, 4, 127, 128 })
        {
            var source = new Sequence(policy, Enumerable.Range(0, count).SelectMany(_ => body).ToArray());
            yield return new RepeatCase($"alternating-{count}", source, new RepeatImage(policy, true, count, body),
                input => Alternating(policy, input, count));
        }
        var interrupted = new Sequence(policy, [.. body, .. body, new(Arithmetic.Add, 1), .. body, .. body]);
        yield return new RepeatCase("interrupted", interrupted, null, input => Interrupted(policy, input));
        var homogeneous = new Sequence(policy, Enumerable.Repeat(addOnly[0], 128).ToArray());
        yield return new RepeatCase("homogeneous-128", homogeneous, new RepeatImage(policy, true, 128, addOnly),
            input => Homogeneous(policy, input));
    }
}

static void Save(string directory)
{
    foreach (var fixture in Cases())
    {
        var path = Path.Combine(directory, fixture.Name);
        File.WriteAllBytes(path + ".was", SequenceCodec.Encode(fixture.Source));
        File.WriteAllBytes(path + ".literal.war",
            RepeatCodec.Encode(new RepeatImage(fixture.Source.Policy, false, 1, fixture.Source.Operations)));
        if (fixture.Repeat is not null)
            File.WriteAllBytes(path + ".repeat.war", RepeatCodec.Encode(fixture.Repeat));
        GraphComparator.Save(directory, fixture.Name, fixture.Source);
    }
    foreach (var policy in ArithmeticFixtures.Policies)
        File.WriteAllBytes(Path.Combine(directory, GroupedImage(policy)), SequenceCodec.Encode(Grouped(policy)));
}

static LabFinding Check(string directory)
{
    int[] inputs = [5, 0, -1, int.MinValue, int.MaxValue, -134_217_729, 134_217_722, 134_217_723];
    var sizes = new List<RepeatMeasurement>();
    var observations = new List<object>();
    var controls = new List<object>();
    var steps = new List<object>();
    var decisive = new List<object>();

    foreach (var fixture in Cases())
    {
        var name = fixture.Name;
        var policy = fixture.Source.Policy.ToString();
        var explicitProgram = Replay.ReopenSequence(directory, name + ".was", fixture.Source);
        var literal = Reopen(directory, name + ".literal.war", fixture.Source, false, 1, fixture.Source.Operations);
        var repeat = fixture.Repeat is { } expected
            ? Reopen(directory, name + ".repeat.war", fixture.Source, true, expected.Copies, expected.Body) : null;
        var graphs = GraphComparator.Reopen(directory, name, fixture.Source);
        var explicitImage = Replay.ImageAt(directory, name + ".was");
        var literalImage = Replay.ImageAt(directory, name + ".literal.war");
        var repeatImage = repeat is null ? null : Replay.ImageAt(directory, name + ".repeat.war");
        var useRepeat = repeatImage is not null && repeatImage.Bytes < literalImage.Bytes;
        var selected = useRepeat ? repeatImage! : literalImage;
        var packed = Replay.ImageAt(directory, name + ".packed.wlp");
        var run = Replay.ImageAt(directory, name + ".run.wlp");
        var graph = packed.Bytes <= run.Bytes ? packed : run;
        var copies = repeat?.Copies;
        var bodyOperations = useRepeat ? repeat!.Body : literal.Body;
        var bodyBytes = SequenceCodec.Encode(new Sequence(fixture.Source.Policy, bodyOperations)).Length
            - 5 - CountWidth(bodyOperations.Length);
        var countBytes = CountWidth(bodyOperations.Length) + (useRepeat ? CountWidth(copies!.Value) : 0);
        const int FrameBytes = 6;
        Require(selected.Bytes == FrameBytes + countBytes + bodyBytes, $"Inconsistent WAR size for {name}.");
        sizes.Add(new RepeatMeasurement(fixture.Label, policy, copies, fixture.Source.Operations.Length, explicitImage,
            literalImage, repeatImage, selected, packed, run, graph, FrameBytes, countBytes, bodyBytes,
            new SizeComparison(explicitImage.Bytes, selected.Bytes), new SizeComparison(graph.Bytes, selected.Bytes)));
        var literalProgram = literal.Expand();
        var repeatProgram = repeat?.Expand();
        foreach (var input in inputs)
        {
            var expectedOutcome = Outcome.Observe(() => fixture.Reference(input));
            var explicitRun = explicitProgram.Run(input);
            var literalRun = literalProgram.Run(input);
            var repeatRun = repeatProgram?.Run(input);
            var packedOutcome = GraphComparator.Observe(graphs.Packed, input);
            var runOutcome = GraphComparator.Observe(graphs.Run, input);
            Require(explicitRun.Outcome == expectedOutcome && literalRun.Outcome == expectedOutcome
                && (repeatRun is null || repeatRun.Outcome == expectedOutcome)
                && packedOutcome == expectedOutcome && runOutcome == expectedOutcome,
                $"An independent C# comparison failed for {name} at {input}.");
            var actual = useRepeat ? repeatRun! : literalRun;
            observations.Add(new
            {
                fixture = fixture.Label, policy, input, expected = expectedOutcome, actual = actual.Outcome, actual.Fault,
                image = selected.Name, packed = packedOutcome, run = runOutcome
            });
            if (fixture.Label != "alternating-4" || input is not (5 or 134_217_723))
                continue;
            decisive.Add(new { policy, input, expected = expectedOutcome, actual, image = selected.Name });
            foreach (var step in actual.Trace)
                steps.Add(new { policy, input, step.Number, step.Operation, step.Before, step.Operand, step.Result });
            if (input == 5)
            {
                Require(actual.Trace.Where(step => step.Operation == nameof(Arithmetic.Multiply)).Select(step => step.Result.Value)
                    .SequenceEqual([16, 38, 82, 170]), $"Wrong alternating sequence results under {policy}.");
                var groupedImage = GroupedImage(fixture.Source.Policy);
                var grouped = Replay.ReopenSequence(directory, groupedImage, Grouped(fixture.Source.Policy)).Run(input);
                var groupedExpected = Outcome.Observe(() => fixture.Source.Policy == Overflow.Checked
                    ? checked((input + 3 + 3 + 3 + 3) * 2 * 2 * 2 * 2)
                    : unchecked((input + 3 + 3 + 3 + 3) * 2 * 2 * 2 * 2));
                Require(grouped.Outcome == groupedExpected && grouped.Outcome.Value == 272 && actual.Outcome.Value == 170,
                    $"The grouped negative control did not disagree under {policy}.");
                controls.Add(new { policy, input, ordered = actual, grouped, groupedExpected, image = Replay.ImageAt(directory, groupedImage), verdict = "refuted" });
            }
            if (input == 134_217_723 && fixture.Source.Policy == Overflow.Checked)
                Require(actual.Fault is { Number: 8, Operation: nameof(Arithmetic.Multiply) }, "Expected a late checked overflow.");
        }
    }

    var firstSavings = ArithmeticFixtures.Policies.Select(policy => new
    {
        policy = policy.ToString(),
        repetitions = sizes.Where(row => row.Policy == policy.ToString() && row.Fixture.StartsWith("alternating-", StringComparison.Ordinal)
            && row.VersusExplicit.BytesSaved > 0).Min(row => row.Repetitions)
    }).ToArray();
    var rejections = ProbeMalformed();
    Require(rejections.All(probe => probe.Rejected), "The WAR decoder accepted a malformed repeat.");
    var repeatSupport = checked((int)new FileInfo(Replay.Lab + "/v3/RepeatCodec.cs").Length);
    var collection = sizes.Sum(row => row.Selected.Bytes);
    var explicitBytes = sizes.Sum(row => row.Explicit.Bytes);
    var graphBytes = sizes.Sum(row => row.Graph.Bytes);
    return new LabFinding(Claim, "tested", true, new
    {
        parentRoute = "arithmetic-sequencing/v2", freshProcess = true, observation = Replay.Observation,
        firstSavings, sizes, steps, decisive, controls, observations, rejections,
        sizeAccounting = new
        {
            commonHost = Replay.Host, deployedPrograms = sizes.Count, repeatSupport, wasSupport = Replay.SequenceSupportBytes,
            explicitImageOnly = new SizeComparison(explicitBytes, collection),
            explicitWithSupport = new SizeComparison(explicitBytes, collection + repeatSupport),
            graphImageOnly = new SizeComparison(graphBytes, collection),
            graphWithSupport = new SizeComparison(graphBytes, collection + Replay.SequenceSupportBytes + repeatSupport)
        }
    });
}

static RepeatImage Reopen(string directory, string name, Sequence source, bool repeated, int count, Operation[] body)
{
    var bytes = File.ReadAllBytes(Path.Combine(directory, name));
    var image = RepeatCodec.Decode(bytes);
    Require(image.Repeated == repeated && image.Copies == count && image.Body.SequenceEqual(body), $"Changed repeat record for {name}.");
    Replay.RequireSequence(source, image.Expand(), name);
    Require(bytes.AsSpan().SequenceEqual(RepeatCodec.Encode(image)), $"Changed repeat bytes for {name}.");
    return image;
}

static Rejection[] ProbeMalformed()
{
    var valid = RepeatCodec.Encode(Cases().First(fixture => fixture.Label == "alternating-4").Repeat!);
    var truncated = Enumerable.Range(0, valid.Length).Select(length => Reject($"truncated-at-{length}", valid[..length]));
    return
    [
        .. truncated,
        Reject("unknown-mode", [.. valid[..5], 2, .. valid[6..]]),
        Reject("oversize-count", [.. valid[..6], 0x81, 0x20, .. valid[7..]]),
        Reject("expansion-over-limit", [.. valid[..6], 0x80, 0x20, .. valid[7..]]),
        Reject("overlong-count", [.. valid[..6], 0x84, 0, .. valid[7..]]),
        Reject("empty-body", [.. valid[..7], 0]),
        Reject("oversize-body", [.. valid[..7], 0x81, 0x20, .. valid[8..]]),
        Reject("unknown-body-operation", [.. valid[..8], 0x7F, .. valid[9..]]),
        Reject("trailing-byte", [.. valid, 0])
    ];

    static Rejection Reject(string probe, byte[] bytes) => Replay.Reject(probe, bytes, wire => RepeatCodec.Decode(wire));
}

static int CountWidth(int count) => count < 128 ? 1 : 2;

static Sequence Grouped(Overflow policy) => new(policy,
    [.. Enumerable.Repeat(new Operation(Arithmetic.Add, 3), 4), .. Enumerable.Repeat(new Operation(Arithmetic.Multiply, 2), 4)]);

static string GroupedImage(Overflow policy) => $"grouped-four-{policy.ToString().ToLowerInvariant()}.was";

static int Alternating(Overflow policy, int x, int count)
{
    for (var copy = 0; copy < count; copy++)
        x = policy == Overflow.Checked ? checked((x + 3) * 2) : unchecked((x + 3) * 2);
    return x;
}

static int Interrupted(Overflow policy, int x)
{
    var first = Alternating(policy, x, 2);
    var middle = policy == Overflow.Checked ? checked(first + 1) : unchecked(first + 1);
    return Alternating(policy, middle, 2);
}

static int Homogeneous(Overflow policy, int x)
{
    for (var copy = 0; copy < 128; copy++)
        x = policy == Overflow.Checked ? checked(x + 3) : unchecked(x + 3);
    return x;
}

internal sealed record RepeatCase(string Label, Sequence Source, RepeatImage? Repeat, Func<int, int> Reference)
{
    internal string Name => $"{Label}-{Source.Policy.ToString().ToLowerInvariant()}";
}

internal sealed record RepeatMeasurement(string Fixture, string Policy, int? Repetitions, int Operations, Image Explicit,
    Image Literal, Image? Repeated, Image Selected, Image Packed, Image Run, Image Graph, int FramingBytes, int CountBytes,
    int BodyBytes, SizeComparison VersusExplicit, SizeComparison VersusGraph);
