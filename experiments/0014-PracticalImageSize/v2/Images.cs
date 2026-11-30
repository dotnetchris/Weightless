using System.IO.Compression;
using System.Text;
using Weightless;

internal enum ProgramKind { Guard, Mapping, History }

internal sealed record ImageFixture(ProgramKind Kind, string Lab, string Name, bool Canonical = false)
{
    internal string InventoryPath => $"{Lab}/evidence-v1/{Name}.wlp";
    internal string RawPath => $"experiments/{InventoryPath}";
    internal string ZlibPath => $"experiments/0014-PracticalImageSize/evidence-v1/{Lab}/{Name}.wlp.zlib";
    internal string SavedPath(string format) => $"{(Canonical ? "independent" : "controls")}/{format}/{Name}.wlp";
}

internal static class Images
{
    internal const string GuardSource = "experiments/0010-AddInputGuards/reference/GuardedAdd.cs";
    internal const string DecoderFile = "PracticalImageDecoder.dll";
    internal const string BundleDecoderFile = "PracticalBundleDecoder.dll";
    internal const string UnsharedBundle = "bundles/unshared.wlp";
    internal const string SharedBundle = "bundles/shared.wlp";
    internal const int CheckedAddBytes = 18;
    internal const int BundleHeaderBytes = 28;

    private const string GuardLab = "0010-AddInputGuards";
    private const string MappingLab = "0011-PropertyMapping";
    private const string HistoryLab = "0012-BalanceHistory";

    internal static readonly ImageFixture[] Fixtures =
    [
        new(ProgramKind.Guard, GuardLab, "from-if", true),
        new(ProgramKind.Mapping, MappingLab, "mapping", true),
        new(ProgramKind.History, HistoryLab, "balance-history", true),
        new(ProgramKind.Guard, GuardLab, "from-helper"),
        new(ProgramKind.Guard, GuardLab, "raised-first-bound"),
        new(ProgramKind.Guard, GuardLab, "reversed-guards"),
        new(ProgramKind.Mapping, MappingLab, "swapped-source-members"),
        new(ProgramKind.Mapping, MappingLab, "reversed-assignments"),
        new(ProgramKind.History, HistoryLab, "append-input-delta"),
        new(ProgramKind.History, HistoryLab, "commit-after-traversal")
    ];

    internal static readonly int[] BoundaryValues = [-65, -64, 63, 64, int.MinValue, int.MaxValue];
    internal static readonly string[] Malformed =
        ["receiver-prefix", "receiver-name", "guard-overlong", "guard-out-of-range", "history-append"];

    internal static object Stage(Graph seed, string directory)
    {
        var source = File.ReadAllText(GuardSource).Replace("\r\n", "\n", StringComparison.Ordinal);
        var imported = GuardBinding.Import(GuardSource, source, seed);
        var explicitBytes = GuardCodec.Encode(imported.Explicit.Plan);
        var helperBytes = GuardCodec.Encode(imported.Helper.Plan);
        foreach (var fixture in Fixtures)
        {
            var raw = File.ReadAllBytes(fixture.RawPath);
            var zlib = File.ReadAllBytes(fixture.ZlibPath);
            var parent = fixture.Name switch { "from-if" => explicitBytes, "from-helper" => helperBytes, _ => raw };
            GraphValidation.Require(parent.AsSpan().SequenceEqual(raw), $"Reimport differs from {fixture.RawPath}.");
            Save(directory, fixture.SavedPath("mixed"), Smallest(raw, zlib));
            Save(directory, fixture.SavedPath("compact"), CompactEncoder.Encode(fixture.Kind, parent));
        }

        var canonical = Fixtures.Where(fixture => fixture.Canonical)
            .Select(fixture => Read(directory, fixture.SavedPath("compact"))).ToArray();
        Save(directory, UnsharedBundle, CompactEncoder.Bundle(canonical, shareAdd: false));
        Save(directory, SharedBundle, CompactEncoder.Bundle(canonical, shareAdd: true));
        foreach (var decoder in new[] { DecoderFile, BundleDecoderFile })
            Save(directory, decoder, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, decoder)));

        foreach (var bound in BoundaryValues)
        {
            var guards = imported.Explicit.Plan.Guards;
            var changed = imported.Explicit.Plan with { Guards = guards.SetItem(0, guards[0] with { LowerBound = bound }) };
            var raw = GuardCodec.Encode(changed);
            Save(directory, BoundPath(bound, "raw"), raw);
            Save(directory, BoundPath(bound, "compact"), CompactEncoder.Encode(ProgramKind.Guard, raw));
        }

        foreach (var extra in AdditionalGuards.Cases)
        {
            var raw = GuardCodec.Encode(new GuardPlan([extra.First, extra.Second], seed));
            Save(directory, CohortPath(extra.Name, "mixed"), Smallest(raw, Compress(raw)));
            Save(directory, CohortPath(extra.Name, "compact"), CompactEncoder.Encode(ProgramKind.Guard, raw));
        }

        var guard = canonical[(int)ProgramKind.Guard];
        var map = canonical[(int)ProgramKind.Mapping];
        var history = canonical[(int)ProgramKind.History];
        var prefixOffset = 6 + map[5];
        Save(directory, MalformedPath("receiver-prefix"), Replace(map, prefixOffset, checked((byte)(map[5] + 1))));
        Save(directory, MalformedPath("receiver-name"), Replace(map, prefixOffset + 2, 0xff));
        const int firstBoundOffset = 7;
        Save(directory, MalformedPath("guard-overlong"), [.. guard[..firstBoundOffset], 0x81, 0, .. guard[(firstBoundOffset + 1)..]]);
        Save(directory, MalformedPath("guard-out-of-range"),
            [.. guard[..firstBoundOffset], 0xff, 0xff, 0xff, 0xff, 0x10, .. guard[(firstBoundOffset + 1)..]]);
        Save(directory, MalformedPath("history-append"), Replace(history, 7, 0xff));

        return new
        {
            path = GuardSource, sha256LfUtf8 = Measurements.Hash(Encoding.UTF8.GetBytes(source)), imported.Compiler,
            explicitForm = new { imported.Explicit.Method, imported.Explicit.Origins },
            helperForm = new { imported.Helper.Method, imported.Helper.Origins }
        };
    }

    internal static string BoundPath(int bound, string format) =>
        FormattableString.Invariant($"guard-boundaries/{format}/{bound}.wlp");
    internal static string CohortPath(string name, string format) => $"additional-guards/{format}/{name}.wlp";
    internal static string MalformedPath(string name) => $"malformed/{name}.wlp";

    internal static byte[] Read(string directory, string path) => File.ReadAllBytes(Path.Combine(directory, path));

    // All programs use the same filename contract. The header distinguishes an image from a zlib stream.
    internal static byte[] Unwrap(byte[] stored)
    {
        if (stored.Length > 0 && stored[0] == (byte)'W')
            return stored;
        using var stream = new MemoryStream(stored, writable: false);
        using var zlib = new ZLibStream(stream, CompressionMode.Decompress);
        using var recovered = new MemoryStream();
        zlib.CopyTo(recovered);
        return recovered.ToArray();
    }

    internal static byte[] Smallest(byte[] raw, byte[] zlib) => raw.Length <= zlib.Length ? raw : zlib;

    internal static byte[] Compress(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(raw);
        return output.ToArray();
    }

    private static void Save(string directory, string path, byte[] bytes)
    {
        var destination = Path.Combine(directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.WriteAllBytes(destination, bytes);
    }

    private static byte[] Replace(byte[] image, int offset, byte value)
    {
        var copy = (byte[])image.Clone();
        copy[offset] = value;
        return copy;
    }
}
