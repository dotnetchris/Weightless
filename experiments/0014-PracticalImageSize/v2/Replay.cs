using System.Runtime.Loader;
using Weightless;
using static BehaviorChecks;

internal static class Replay
{
    internal const string Claim = "The compact practical formats and shared checked Add preserve the tested caller observations. Complete sizes are compared against the smallest retained v1 files and an equally indexed unshared bundle.";

    internal static LabFinding Run(string directory)
    {
        var checks = new BehaviorChecks();
        string current = "loading saved decoders";
        try
        {
            var expand = Load<Func<byte[], byte[]>>(Images.DecoderFile, "ImageDecoder", "Expand");
            var readEntry = Load<Func<byte[], int, byte[]>>(Images.BundleDecoderFile, "BundleDecoder", "Read");
            var baseline = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var candidate = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var fixture in Images.Fixtures)
            {
                current = $"reopening {fixture.Name}";
                var raw = File.ReadAllBytes(fixture.RawPath);
                var retainedZlib = File.ReadAllBytes(fixture.ZlibPath);
                var storedBaseline = Saved(fixture.SavedPath("mixed"));
                var mixed = Images.Unwrap(storedBaseline);
                var compact = expand(Images.Unwrap(Saved(fixture.SavedPath("compact"))));
                CheckBytes("mixed", fixture.Name, Images.Smallest(raw, retainedZlib), storedBaseline, control: true);
                CheckBytes("mixed", fixture.Name, raw, mixed, control: true);
                CheckBytes("compact", fixture.Name, raw, compact, control: !fixture.Canonical);
                baseline.Add(fixture.InventoryPath, mixed);
                candidate.Add(fixture.InventoryPath, compact);
            }

            var explicitFixture = Images.Fixtures.Single(fixture => fixture.Name == "from-if");
            var helperFixture = Images.Fixtures.Single(fixture => fixture.Name == "from-helper");
            CheckBytes("compact", "identical Roslyn guard forms", Saved(explicitFixture.SavedPath("compact")),
                Saved(helperFixture.SavedPath("compact")), control: true);

            current = "running mixed v1 behavior checks";
            RunFiles("mixed", baseline);
            current = "running compact v2 behavior checks";
            RunFiles("compact", candidate);

            current = "reopening and executing the unshared bundle";
            RunBundle("bundle-unshared", Images.UnsharedBundle, candidate, readEntry, expand);
            current = "reopening and executing the shared bundle";
            RunBundle("bundle-shared", Images.SharedBundle, candidate, readEntry, expand);

            current = "probing guard field boundaries";
            RunBoundaries(expand);
            current = "running the additional guard cohort";
            RunAdditional(expand);
            current = "probing malformed saved images";
            RunMalformed(expand);

            current = "measuring complete files";
            var measurement = Measurements.Report(directory, checks.Results);
            var firstDiscrepancy = checks.Results.FirstOrDefault(check => !check.Match);
            var failedControls = checks.Results.Any(check => !check.Match && (check.Control || check.Representation == "mixed"));
            var verdict = failedControls ? "failed" : firstDiscrepancy is not null ? "refuted" : "tested";
            return new(Claim, verdict, verdict == "tested", new
            {
                measurement, firstDiscrepancy, checks = checks.Results, checkCount = checks.Results.Count
            });
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new(Claim, "failed", false, new
            {
                firstDiscrepancy = new { step = current, error = error.Message },
                checks = checks.Results
            });
        }

        byte[] Saved(string file) => Images.Read(directory, file);

        T Load<T>(string file, string type, string method) where T : Delegate
        {
            // Load the precise DLL being charged and retained, even if a newer build is beside the harness.
            var path = Path.GetFullPath(Path.Combine(directory, file));
            var assembly = new AssemblyLoadContext(file).LoadFromAssemblyPath(path);
            return assembly.GetType($"Weightless.Research.PracticalSize.{type}", throwOnError: true)!
                .GetMethod(method)!.CreateDelegate<T>();
        }

        void CheckBytes(string representation, string name, byte[] expected, byte[] actual, bool control = false) =>
            checks.Add(representation, "wire", name,
                new { bytes = expected.Length, sha256 = Measurements.Hash(expected) },
                new { bytes = actual.Length, sha256 = Measurements.Hash(actual) },
                expected.AsSpan().SequenceEqual(actual), control);

        byte[] Select(IReadOnlyDictionary<string, byte[]> files, string name) =>
            files[Images.Fixtures.Single(fixture => fixture.Name == name).InventoryPath];

        void RunFiles(string representation, Dictionary<string, byte[]> files)
        {
            checks.RunGuards(representation, GuardCodec.Decode(Select(files, "from-if")), GuardCodec.Decode(Select(files, "from-helper")));
            checks.RunMapping(representation, MappingCodec.Decode(Select(files, "mapping")),
                MappingCodec.Decode(Select(files, "reversed-assignments")), MappingCodec.Decode(Select(files, "swapped-source-members")));
            checks.RunHistory(representation, HistoryCodec.Decode(Select(files, "balance-history")),
                HistoryCodec.Decode(Select(files, "append-input-delta")), HistoryCodec.Decode(Select(files, "commit-after-traversal")));
            checks.RunInventory(representation, path => files[path]);
        }

        void RunBundle(string representation, string file, Dictionary<string, byte[]> candidate,
            Func<byte[], int, byte[]> readEntry, Func<byte[], byte[]> expand)
        {
            var bytes = Saved(file);
            var files = new Dictionary<string, byte[]>(candidate, StringComparer.Ordinal);
            foreach (var fixture in Images.Fixtures.Where(fixture => fixture.Canonical))
            {
                var image = readEntry(bytes, (int)fixture.Kind);
                CheckBytes(representation, fixture.Name, Saved(fixture.SavedPath("compact")), image);
                files[fixture.InventoryPath] = expand(image);
            }

            // The inventory's positive cases use the bundle. Its separate mutations use the compact control files.
            checks.RunInventory(representation, path => files[path]);
        }

        void RunBoundaries(Func<byte[], byte[]> expand)
        {
            foreach (var bound in Images.BoundaryValues)
            {
                var raw = Saved(Images.BoundPath(bound, "raw"));
                var expanded = expand(Saved(Images.BoundPath(bound, "compact")));
                var name = FormattableString.Invariant($"first bound {bound}");
                CheckBytes("compact", name, raw, expanded, control: true);
                var plan = GuardCodec.Decode(expanded);
                checks.Equal("compact", "guard-boundary", name, bound, plan.Guards[0].LowerBound, control: true);

                var belowOrEqual = bound == int.MinValue ? bound : bound - 1;
                foreach (var input in new[] { belowOrEqual, bound }.Distinct())
                {
                    var reference = ObserveGuard(() =>
                    {
                        ArgumentOutOfRangeException.ThrowIfLessThan(input, bound, "a");
                        return new GuardObservation(input);
                    });
                    checks.Equal("compact", "guard-boundary", FormattableString.Invariant($"{input} at {bound}"),
                        reference, ObserveGuard(() => plan.Execute(input, 0)), control: true);
                }
            }
        }

        void RunAdditional(Func<byte[], byte[]> expand)
        {
            foreach (var extra in AdditionalGuards.Cases)
            {
                var suite = $"additional/{extra.Name}";
                var storedBaseline = Saved(Images.CohortPath(extra.Name, "mixed"));
                var raw = Images.Unwrap(storedBaseline);
                var expanded = expand(Saved(Images.CohortPath(extra.Name, "compact")));
                CheckBytes("mixed", extra.Name, Images.Smallest(raw, Images.Compress(raw)), storedBaseline, control: true);
                CheckBytes("compact", extra.Name, raw, expanded);
                var v1 = GuardCodec.Decode(raw);
                var v2 = GuardCodec.Decode(expanded);
                foreach (var a in ProbeValues(0, extra))
                foreach (var b in ProbeValues(1, extra))
                {
                    var name = FormattableString.Invariant($"({a},{b})");
                    var reference = ObserveGuard(() => new GuardObservation(extra.Reference(a, b)));
                    checks.Equal("mixed", suite, name, reference, ObserveGuard(() => v1.Execute(a, b)));
                    checks.Equal("compact", suite, name, reference, ObserveGuard(() => v2.Execute(a, b)));
                }
            }
        }

        void RunMalformed(Func<byte[], byte[]> expand)
        {
            foreach (var name in Images.Malformed)
            {
                string? rejected = null;
                try
                {
                    var expanded = expand(Saved(Images.MalformedPath(name)));
                    if (name.StartsWith("receiver-", StringComparison.Ordinal))
                        MappingCodec.Decode(expanded);
                    else if (name == "history-append")
                        HistoryCodec.Decode(expanded);
                    else
                        GuardCodec.Decode(expanded);
                }
                catch (InvalidDataException error)
                {
                    rejected = error.Message;
                }
                checks.Add("compact", "malformed", name, "InvalidDataException", rejected, rejected is not null, control: true);
            }
        }
    }

    private static IEnumerable<int> ProbeValues(byte operand, GuardFixture fixture)
    {
        var bound = (fixture.First.Operand == operand ? fixture.First : fixture.Second).LowerBound;
        int[] values = [int.MinValue, bound == int.MinValue ? bound : bound - 1, bound, 0, 1, int.MaxValue];
        return values.Distinct();
    }
}
