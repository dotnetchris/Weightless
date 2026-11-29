using System.Security.Cryptography;

internal sealed record FileMeasurement(string File, int Bytes, string Sha256);
internal sealed record SizeChange(int BaselineBytes, int CandidateBytes, int BytesSaved, decimal PercentSaved, string Outcome)
{
    internal static SizeChange Compare(int baseline, int candidate)
    {
        var saved = baseline - candidate;
        return new(baseline, candidate, saved, Math.Round(100m * saved / baseline, 2),
            saved switch { > 0 => "shrank", < 0 => "grew", _ => "tied" });
    }
}

internal static class Measurements
{
    internal static object Report(string directory, IReadOnlyList<Check> checks)
    {
        var decoder = Measure(directory, Images.DecoderFile);
        var bundleDecoder = Measure(directory, Images.BundleDecoderFile);
        var files = Images.Fixtures.Select(fixture =>
        {
            var baseline = Measure(directory, fixture.SavedPath("mixed"));
            var candidate = Measure(directory, fixture.SavedPath("compact"));
            var raw = Measure(".", fixture.RawPath);
            var zlib = Measure(".", fixture.ZlibPath);
            return new
            {
                program = fixture.Kind.ToString(),
                fixture.Name, fixture.Canonical, raw, zlib,
                baselineFormat = raw.Bytes <= zlib.Bytes ? "raw v1" : "zlib v1",
                baseline, candidate,
                imageOnly = SizeChange.Compare(baseline.Bytes, candidate.Bytes),
                versusRaw = SizeChange.Compare(raw.Bytes, candidate.Bytes),
                baselineSharedBytes = 0,
                compactSharedBytes = decoder.Bytes,
                standaloneFirstUse = SizeChange.Compare(baseline.Bytes, candidate.Bytes + decoder.Bytes),
                callerBehavior = Verdict(checks.Where(check =>
                    check.Suite.StartsWith(fixture.Kind.ToString(), StringComparison.OrdinalIgnoreCase) ||
                    check.Suite == "wire" && check.Case == fixture.Name ||
                    !fixture.Canonical && check.Suite == "inventory"))
            };
        }).ToArray();
        var canonical = files.Where(file => file.Canonical).ToArray();
        var mixedBytes = canonical.Sum(file => file.baseline.Bytes);
        var compactBytes = canonical.Sum(file => file.candidate.Bytes);

        var unshared = Measure(directory, Images.UnsharedBundle);
        var shared = Measure(directory, Images.SharedBundle);
        var bundleExtensions = decoder.Bytes + bundleDecoder.Bytes;

        var boundarySizes = Images.BoundaryValues.Select(bound =>
        {
            var baseline = Measure(directory, Images.BoundPath(bound, "raw"));
            var candidate = Measure(directory, Images.BoundPath(bound, "compact"));
            using var stream = new MemoryStream(Images.Read(directory, candidate.File), writable: false) { Position = 7 };
            using var reader = new BinaryReader(stream);
            var boundStart = stream.Position;
            reader.Read7BitEncodedInt();
            return new
            {
                bound, baseline, candidate,
                changedBoundOnly = SizeChange.Compare(sizeof(int), (int)(stream.Position - boundStart)),
                imageOnly = SizeChange.Compare(baseline.Bytes, candidate.Bytes)
            };
        }).ToArray();

        var additional = AdditionalGuards.Cases.Select(extra =>
        {
            var baseline = Measure(directory, Images.CohortPath(extra.Name, "mixed"));
            var candidate = Measure(directory, Images.CohortPath(extra.Name, "compact"));
            var raw = Images.Unwrap(Images.Read(directory, baseline.File));
            var zlibBytes = Images.Compress(raw).Length;
            return new
            {
                extra.Name, rawBytes = raw.Length, zlibBytes, baseline, candidate,
                imageOnly = SizeChange.Compare(baseline.Bytes, candidate.Bytes),
                callerBehavior = Verdict(checks.Where(check => check.Suite == $"additional/{extra.Name}"))
            };
        }).ToArray();
        var withAdditionalBaseline = mixedBytes + additional.Sum(item => item.baseline.Bytes);
        var withAdditionalCandidate = compactBytes + additional.Sum(item => item.candidate.Bytes);
        var remainingDeficit = decoder.Bytes - (withAdditionalBaseline - withAdditionalCandidate);
        const int mostSavedPerNewTwoGuardProgram = 6;

        return new
        {
            host = ".NET 10, built-in zlib, v1 typed decoders, interpreter and CLR bindings, plus the common raw/zlib header dispatch.",
            fileLookup = "One directory and three caller-known filenames. Both formats use their existing in-file headers, with zero external selector or manifest bytes.",
            decoder, bundleDecoder,
            independent = new
            {
                files,
                rawTotalBytes = canonical.Sum(file => file.raw.Bytes),
                zlibTotalBytes = canonical.Sum(file => file.zlib.Bytes),
                imageOnly = SizeChange.Compare(mixedBytes, compactBytes),
                baselineSharedBytes = 0,
                compactSharedBytes = decoder.Bytes,
                charged = SizeChange.Compare(mixedBytes, compactBytes + decoder.Bytes),
                callerBehavior = Verdict(checks.Where(check => check.Representation is "mixed" or "compact"))
            },
            guardBoundaries = boundarySizes,
            bundles = new
            {
                lookup = "Guard, mapping and history use fixed entries 0, 1 and 2. An in-file header and two offset/length pairs per entry are included in both files.",
                directoryAndHeaderBytes = Images.BundleHeaderBytes,
                checkedAddBytes = Images.CheckedAddBytes,
                unshared, shared,
                imageOnly = SizeChange.Compare(unshared.Bytes, shared.Bytes),
                commonSharedBytes = bundleExtensions,
                addedSharedDecoderBytes = 0,
                charged = SizeChange.Compare(unshared.Bytes + bundleExtensions, shared.Bytes + bundleExtensions),
                sharedVersusStrongestIndependentCharged = SizeChange.Compare(mixedBytes, shared.Bytes + bundleExtensions),
                callerBehavior = Verdict(checks.Where(check => check.Representation is "bundle-unshared" or "bundle-shared"))
            },
            additionalPrograms = new
            {
                programs = additional,
                cohortImageOnly = SizeChange.Compare(additional.Sum(item => item.baseline.Bytes), additional.Sum(item => item.candidate.Bytes)),
                combinedImageOnly = SizeChange.Compare(withAdditionalBaseline, withAdditionalCandidate),
                combinedCharged = SizeChange.Compare(withAdditionalBaseline, withAdditionalCandidate + decoder.Bytes),
                mostSavedPerNewTwoGuardProgram,
                optimisticMinimumFurtherProgramsForPositiveSaving = remainingDeficit < 0 ? 0 :
                    remainingDeficit / mostSavedPerNewTwoGuardProgram + 1,
                qualification = "The lower bound assumes each further distinct two-guard program saves the maximum six bytes against its strongest v1 choice. No collection of that size was tested."
            },
            malformedImages = Images.Malformed.Select(name => Measure(directory, Images.MalformedPath(name))).ToArray()
        };
    }

    internal static FileMeasurement Measure(string directory, string path)
    {
        var bytes = Images.Read(directory, path);
        return new(path, bytes.Length, Hash(bytes));
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string Verdict(IEnumerable<Check> checks) =>
        checks.All(check => check.Match) ? "tested" : "discrepancy";
}
