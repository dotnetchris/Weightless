namespace Weightless.Milestone;

// The pass/fail rule for the tenfold milestone in GOALS.md, "How we will recognize tenfold compaction".
// It decides a collection from byte counts and behavior verdicts that a benchmark has already measured.
// Choosing the baseline for each program and replaying its behavior happen before this rule runs.

/// <summary>How one program in the collection is stored on the candidate side.</summary>
internal abstract record Representation
{
    private Representation() { }

    /// <summary>Encoded with the frozen vocabulary. <paramref name="Bytes"/> is the complete stored size, including framing.</summary>
    internal sealed record Encoded(long Bytes) : Representation;

    /// <summary>Not expressible in the vocabulary and stored another way. The image and the framing that routes to it are both charged.</summary>
    internal sealed record Fallback(long ImageBytes, long FramingBytes) : Representation;

    /// <summary>Neither encoded nor given a counted fallback: an explicit coverage failure.</summary>
    internal sealed record Unrepresented() : Representation;
}

/// <summary>One program of the held-out collection.</summary>
/// <param name="BaselineBytes">Complete size of the strongest applicable existing encoding of the same behavior.</param>
/// <param name="ObservationsMatch">Whether every observation its contract requires matched the independent reference.</param>
internal sealed record HeldOutProgram(string Name, long BaselineBytes, Representation Candidate, bool ObservationsMatch);

/// <summary>Material every candidate program depends on, such as the vocabulary or a decoder extension. Charged once per collection.</summary>
internal sealed record SharedCost(string Name, long Bytes);

internal sealed record Collection(string Name, IReadOnlyList<HeldOutProgram> Programs, IReadOnlyList<SharedCost> Shared);

internal enum Shortfall { Coverage, Behavior, Ratio }

internal sealed record Finding(Shortfall Kind, string Subject, string Detail);

internal sealed record Evaluation(
    string Collection,
    int ProgramCount,
    long BaselineBytes,
    long ProgramBytes,
    long SharedBytes,
    bool CoverageComplete,
    IReadOnlyList<Finding> Findings)
{
    /// <summary>Candidate program bytes plus every shared cost, counted once.</summary>
    internal long ChargedBytes => ProgramBytes + SharedBytes;

    /// <summary>The largest charged total that passes: the baseline total divided by the required ratio, rounded down.</summary>
    internal long BudgetBytes => BaselineBytes / MilestoneAccounting.RequiredRatio;

    /// <summary>Baseline over charged bytes. Withheld when a program is unrepresented, because the represented subset would overstate it.</summary>
    internal decimal? Ratio => CoverageComplete && ChargedBytes > 0 ? (decimal)BaselineBytes / ChargedBytes : null;

    internal bool Passed => Findings.Count == 0;
}

internal static class MilestoneAccounting
{
    internal const int RequiredRatio = 10;

    /// <summary>
    /// Passes when every program is represented, every represented program matched its required observations,
    /// and <c>total baseline bytes &gt;= RequiredRatio × (total candidate bytes + shared bytes)</c>.
    /// </summary>
    internal static Evaluation Evaluate(Collection collection)
    {
        Validate(collection);

        var findings = new List<Finding>();
        long baseline = 0, programBytes = 0;
        foreach (var program in collection.Programs)
        {
            baseline = checked(baseline + program.BaselineBytes);
            switch (program.Candidate)
            {
                case Representation.Encoded encoded:
                    programBytes = checked(programBytes + encoded.Bytes);
                    break;
                case Representation.Fallback fallback:
                    programBytes = checked(programBytes + fallback.ImageBytes + fallback.FramingBytes);
                    break;
                case Representation.Unrepresented:
                    findings.Add(new(Shortfall.Coverage, program.Name, "No encoding and no counted fallback."));
                    continue;
                default:
                    throw new ArgumentException($"Unknown representation for {program.Name}.", nameof(collection));
            }

            if (!program.ObservationsMatch)
                findings.Add(new(Shortfall.Behavior, program.Name, "A required caller observation did not match the reference."));
        }

        var shared = collection.Shared.Aggregate(0L, (sum, cost) => checked(sum + cost.Bytes));
        var charged = checked(programBytes + shared);
        var coverageComplete = findings.All(finding => finding.Kind != Shortfall.Coverage);

        // The ratio is decided only over a complete collection. Dropping a program cannot be allowed to rescue it.
        // For nonnegative integers, baseline >= 10 × charged exactly when charged <= floor(baseline / 10).
        // Dividing the baseline gives the same verdict without overflowing near long.MaxValue.
        if (coverageComplete && charged > baseline / RequiredRatio)
            findings.Add(new(Shortfall.Ratio, collection.Name,
                $"Charged {charged} B ({programBytes} B programs + {shared} B shared) exceeds the {baseline / RequiredRatio} B budget for {baseline} B of baseline."));

        return new Evaluation(collection.Name, collection.Programs.Count, baseline, programBytes, shared,
            coverageComplete, findings);
    }

    private static void Validate(Collection collection)
    {
        if (collection.Programs.Count == 0)
            throw new ArgumentException("A collection needs at least one program.", nameof(collection));

        RequireUnique(collection.Programs.Select(program => program.Name), "program");
        // A shared cost listed twice would be charged twice. List it once; the rule charges it once.
        RequireUnique(collection.Shared.Select(cost => cost.Name), "shared cost");

        foreach (var program in collection.Programs)
        {
            RequirePositive(program.BaselineBytes, $"{program.Name} baseline bytes");
            switch (program.Candidate)
            {
                case Representation.Encoded encoded:
                    RequirePositive(encoded.Bytes, $"{program.Name} encoded bytes");
                    break;
                case Representation.Fallback fallback:
                    RequirePositive(fallback.ImageBytes, $"{program.Name} fallback image bytes");
                    RequireNonNegative(fallback.FramingBytes, $"{program.Name} fallback framing bytes");
                    break;
            }
        }

        foreach (var cost in collection.Shared)
            RequireNonNegative(cost.Bytes, $"{cost.Name} shared bytes");
    }

    private static void RequireUnique(IEnumerable<string> names, string kind)
    {
        var duplicate = names.GroupBy(name => name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"Duplicate {kind} '{duplicate.Key}'.");
    }

    private static void RequirePositive(long value, string what)
    {
        if (value < 1) throw new ArgumentOutOfRangeException(what, value, "Must be at least 1 byte.");
    }

    private static void RequireNonNegative(long value, string what)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(what, value, "Must not be negative.");
    }
}
