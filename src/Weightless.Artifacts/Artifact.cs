using System.IO.Compression;
using System.Text.Json;

namespace Weightless.Artifacts;

public sealed class Artifact
{
    internal const string Schema = "weightless.experiment/1";
    private const string PilotHtml = "68F7626D01F288094A249537C8E1BC7AA59A70D07F4BE0B9F2E996D7AC46397F";
    private const string PilotZip = "74DBDACFF2D8F63E81CB2B2E6554503B15FDD630AC6F34E7775BCECAD7701A6A";

    private readonly Dictionary<string, byte[]> files;
    private readonly byte[] archive;
    private readonly Manifest manifest;

    private Artifact(Manifest manifest, Dictionary<string, byte[]> files, byte[] archive)
    {
        this.manifest = manifest;
        this.files = files;
        this.archive = archive;
        PayloadSha256 = Format.Hash(archive);
    }

    public Manifest Inspect() => Format.ReadJson<Manifest>(files["manifest.json"]);
    public string PayloadSha256 { get; }
    public int PayloadBytes => archive.Length;
    public string SnapshotId => manifest.SnapshotId;
    public bool Complete => manifest.Snapshot.Complete;
    internal Snapshot Snapshot => manifest.Snapshot;
    internal IReadOnlyDictionary<string, byte[]> Files => files;
    internal string EncodedArchive => Convert.ToBase64String(archive);

    internal static Artifact Create(Snapshot snapshot, SortedDictionary<string, byte[]> evidence)
    {
        var manifest = new Manifest(Schema, Format.Hash(Format.Canonical(snapshot)), snapshot);
        var manifestBytes = Format.Canonical(manifest);
        Format.Require(manifestBytes.Length <= Format.MaxManifest, "Manifest exceeds format size limit.");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["manifest.json"] = manifestBytes };
        foreach (var (path, bytes) in evidence) files.Add(path, bytes);
        Validate(manifest, files);
        return new Artifact(manifest, files, StoredZip.Write(files));
    }

    internal static Artifact ReadArchive(byte[] archive)
    {
        var files = StoredZip.Read(archive);
        var manifest = Format.ReadJson<Manifest>(files["manifest.json"]);
        Format.Require(files["manifest.json"].AsSpan().SequenceEqual(Format.Canonical(manifest)), "Noncanonical manifest.");
        Validate(manifest, files);
        Format.Require(Format.Canonical(manifest.Snapshot.Relationships).AsSpan()
            .SequenceEqual(Format.Canonical(Capture.ReadCube(files))),
            "Manifest relationships differ from the retained semantic cube.", ArtifactError.Corrupt);
        return new Artifact(manifest, files, archive);
    }

    private static void Validate(Manifest manifest, Dictionary<string, byte[]> files)
    {
        var snapshot = manifest.Snapshot;
        Format.Require(manifest.Schema == Schema && snapshot is not null, "Unsupported manifest.");
        ArgumentNullException.ThrowIfNull(snapshot);
        Format.Require(snapshot.Id is { Length: > 0 and <= 100 } && snapshot.Roots is not null &&
            snapshot.Published is not null && snapshot.Dependencies is not null && snapshot.Omissions is not null &&
            snapshot.Reproduction is not null && snapshot.Relationships is not null &&
            snapshot.Entries is not null && snapshot.EmptyDirectories is not null &&
            (snapshot.PreviousPayloadSha256 is null || Format.Digest(snapshot.PreviousPayloadSha256)),
            "Invalid snapshot fields.");
        Format.Require(manifest.SnapshotId == Format.Hash(Format.Canonical(snapshot)), "Snapshot digest differs.", ArtifactError.Corrupt);
        Format.Require(files.Count <= Format.MaxEntries && snapshot.Entries!.Length + 1 == files.Count &&
            snapshot.EmptyDirectories!.Length + files.Count <= Format.MaxEntries, "Manifest inventory count differs.");
        Format.PathSet(files.Keys, snapshot.EmptyDirectories!.Select(p => "evidence/" + p));
        Format.Require(snapshot.Entries.Select(e => e.ArchivePath).SequenceEqual(files.Keys.Skip(1)), "Manifest inventory order differs.");
        foreach (var entry in snapshot.Entries)
        {
            Format.PathName(entry.OriginalPath);
            Format.Require(entry.Kind == "file" && entry.ArchivePath == "evidence/" + entry.OriginalPath &&
                entry.MediaType == Capture.MediaType(entry.OriginalPath) && entry.Role is "retained-evidence" or "source" or "record",
                "Unsupported manifest entry.");
            var data = files[entry.ArchivePath];
            Format.Require(data.Length <= Format.MaxFile && entry.Bytes == data.Length && entry.Sha256 == Format.Hash(data),
                "Evidence length or digest differs.", ArtifactError.Corrupt);
        }
    }

    public void Extract(string path, CancellationToken token = default) =>
        SafeFiles.ExtractNew(path, files, Snapshot.EmptyDirectories.Select(p => "evidence/" + p), token);

    public void SaveArchive(string path, CancellationToken token = default) =>
        SafeFiles.WriteNew(path, archive, p => Format.Require(Format.Hash(Format.ReadFile(p, Format.MaxZip)) == PayloadSha256,
            "Written ZIP digest differs.", ArtifactError.Corrupt), token);

    public static Artifact ImportPilot(string path)
    {
        var html = Format.ReadFile(path, Format.MaxHtml);
        Format.Require(Format.Hash(html) == PilotHtml, "Input differs from the pinned 0016/v1 pilot.", ArtifactError.Policy);
        const string marker = """<script id="weightless-payload" type="application/octet-stream">""";
        var document = Format.Utf8.GetString(html);
        var start = document.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var zip = Convert.FromBase64String(document[start..document.IndexOf("</script>", start, StringComparison.Ordinal)]);
        Format.Require(Format.Hash(zip) == PilotZip, "Pinned pilot ZIP digest differs.", ArtifactError.Corrupt);

        using var archive = new ZipArchive(new MemoryStream(zip));
        using var originalManifest = JsonDocument.Parse(archive.GetEntry("manifest.json")!.Open());
        var original = originalManifest.RootElement.GetProperty("snapshot");
        var revision = original.GetProperty("revision").GetString();
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var entries = new List<Entry>();
        foreach (var entry in archive.Entries.Skip(1))
        {
            using var data = entry.Open();
            using var buffer = new MemoryStream();
            data.CopyTo(buffer);
            var bytes = buffer.ToArray();
            var name = "evidence/" + entry.FullName;
            files.Add(name, bytes);
            entries.Add(new Entry(name, entry.FullName, "file", "record", bytes.Length,
                Format.Hash(bytes), Capture.MediaType(entry.FullName), revision));
        }
        var snapshot = new Snapshot("initial-0001-0005", revision,
            original.GetProperty("roots").EnumerateArray().Select(r => r.GetString()!).Order(StringComparer.Ordinal).ToArray(),
            [], [], [
                new Dependency(".NET SDK", "10.0.401", null, "https://dotnet.microsoft.com/download/dotnet/10.0", "Replay the core suite."),
                new Dependency("Lean", "4.8.0", null, "https://releases.lean-lang.org/", "Recheck the archived model theorem.")
            ], [], [originalManifest.RootElement.GetProperty("replay").GetString()!], Capture.ReadCube(files), PilotZip,
            entries.OrderBy(e => e.ArchivePath, StringComparer.Ordinal).ToArray());
        return Create(snapshot, files);
    }
}
