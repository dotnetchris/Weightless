using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

try
{
    return Run(args);
}
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
    or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

// Golden publication for one reviewed Git tree. No worktree input, discovery or arbitrary archive extraction.
static int Run(string[] args)
{
    const string revision = "f9a46e728410d55c018e0fdd41c68883685b0de0";
    const string corpus = "experiments/0004-TypedContext/evidence-v1/";
    string[] roots = ["LICENSE", "Weightless.slnx", "docs/GRAPH-FORMAT-V1.md",
    "docs/THANKSGIVING-AGENT-HANDOFF.md", "experiments", "src/Weightless"];
    if (args is not ["build" or "check", var path])
    {
        Console.Error.WriteLine("Run from repository root: build NEW.html | check EXISTING.html");
        return 2;
    }

    var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
    using (var listing = Git(["ls-tree", "-rz", revision, "--", .. roots]))
    using (var batch = Git("cat-file", "--batch"))
    {
        var tree = listing.StandardOutput.ReadToEnd();
        var output = batch.StandardOutput.BaseStream;
        foreach (var line in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            Require(line.StartsWith("100644 blob ", StringComparison.Ordinal), "Unexpected Git mode");
            var parts = line.Split('\t');
            var oid = parts[0].Split(' ')[2];
            batch.StandardInput.Write(oid + "\n");
            batch.StandardInput.Flush();
            var header = new StringBuilder();
            int b;
            while ((b = output.ReadByte()) != '\n')
            {
                Require(b >= 0 && header.Length < 100, "Truncated Git response");
                header.Append((char)b);
            }
            var fields = header.ToString().Split(' ');
            Require(fields is [_, "blob", _] && fields[0] == oid, "Git blob unavailable");
            var bytes = new byte[int.Parse(fields[2], System.Globalization.CultureInfo.InvariantCulture)];
            output.ReadExactly(bytes);
            Require(output.ReadByte() == '\n', "Missing Git delimiter");
            files.Add(parts[1], bytes);
        }
        batch.StandardInput.Close();
        listing.WaitForExit();
        batch.WaitForExit();
        Require(listing.ExitCode == 0 && batch.ExitCode == 0, "Fetch full history including f9a46e7.");
    }
    Require(files.Count == 50, $"Unexpected scope: {files.Count} blobs");
    JsonNode Record(string name) => JsonNode.Parse(files[name])!;
    var timing = Record(corpus + "timings.json")["metadata"]!;
    var sources = files.Where(f => f.Key.EndsWith(".cs", StringComparison.Ordinal)
        || f.Key.EndsWith(".csproj", StringComparison.Ordinal)
        || f.Key == "experiments/0001-Addition/checked-transfer-v1.json")
        .Select(f => $"{f.Key} {Hash(f.Value)}").ToArray();
    Require(sources.Length == 17 && Hash(Encoding.UTF8.GetBytes(string.Join('\n', sources))) ==
        timing["sourceSha256"]!.ToString(), "Benchmark.SourceHash differs");
    var seeds = Record(corpus + "provenance.json")["sources"]!.AsArray();
    Require(seeds.Count == 5 && seeds.All(s => Hash(files[s!["path"]!.ToString()]) == s["sha256"]!.ToString()),
        "Seed provenance differs");
    var cube = Record("experiments/semantic-cube-v1.json");
    foreach (var graph in cube["graphs"]!.AsArray())
        Require(files.ContainsKey("experiments/" + graph!["artifact"]), "Missing graph");
    foreach (var relation in cube["relationships"]!.AsArray())
        foreach (var reference in relation!["evidence"]!.AsArray())
            Require(files.ContainsKey("experiments/" + reference), "Missing relationship evidence");

    var entries = files.Select(f => new { path = f.Key, bytes = f.Value.Length, sha256 = Hash(f.Value) }).ToArray();
    var snapshot = new { id = "initial-0001-0005", revision, roots, entries };
    var snapshotId = Hash(JsonSerializer.SerializeToUtf8Bytes(snapshot));
    Require(snapshotId == "29549AF63619F2ADB72B67461D25BEDAB08DE087A9D775E32FF950E393FDD3D1",
        "The initial series must retain its fixed snapshot");
    var manifest = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "weightless.initial-pilot/1",
        snapshotId,
        snapshot,
        scope = "All tracked blobs under roots at revision. No working tree, caches or external tools.",
        reproduction = "External .NET SDK 10.0.401 and Lean 4.8.0 required. See experiment READMEs.",
        replay = "dotnet run -c Release --project src/Weightless -- suite artifacts/thanksgiving",
        license = "LICENSE"
    });
    var archive = Pack(manifest, files);
    var envelope = JsonSerializer.Serialize(new
    {
        format = "weightless.initial-pilot",
        version = 1,
        payloadEncoding = "base64",
        payloadMediaType = "application/zip",
        payloadSha256 = Hash(archive),
        payloadBytes = archive.Length
    });
    var script = Resource("reader.js");
    var html = Resource("reader.html")
        .Replace("@@csp@@", Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script))))
        .Replace("@@revision@@", revision).Replace("@@snapshot@@", snapshotId)
        .Replace("@@digest@@", Hash(archive)).Replace("@@envelope@@", envelope)
        .Replace("@@payload@@", Convert.ToBase64String(archive)).Replace("@@script@@", script);
    var expected = Encoding.UTF8.GetBytes(html);
    if (args[0] == "build")
    {
        var target = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, expected);
            Check(temp);
            File.Move(temp, target);
        }
        finally { File.Delete(temp); }
    }
    else Check(path);
    Console.WriteLine($"Verified {files.Count} blobs, 17 benchmark inputs and {seeds.Count} provenance entries.");
    Console.WriteLine($"Snapshot {snapshotId}\nZIP      {Hash(archive)}\nHTML     {Hash(expected)}");
    return 0;

    void Check(string file)
    {
        // Compare with a fresh build before opening the embedded ZIP. Only this exact pilot is accepted.
        Require(new FileInfo(file).Length == expected.Length, "Unexpected document length");
        var document = File.ReadAllBytes(file);
        Require(document.AsSpan().SequenceEqual(expected), "Publication differs from the fixed pilot");
        var content = Encoding.UTF8.GetString(document);
        const string marker = """<script id="weightless-payload" type="application/octet-stream">""";
        var start = content.IndexOf(marker, StringComparison.Ordinal);
        Require(start >= 0 && start == content.LastIndexOf(marker, StringComparison.Ordinal), "Payload marker");
        start += marker.Length;
        var recovered = Convert.FromBase64String(content[start..content.IndexOf("</script>", start, StringComparison.Ordinal)]);
        Require(recovered.AsSpan().SequenceEqual(archive), "Payload mismatch");
        using var zip = new ZipArchive(new MemoryStream(recovered), ZipArchiveMode.Read);
        Require(zip.Entries.Select(e => e.FullName).SequenceEqual(files.Keys.Prepend("manifest.json")), "Inventory mismatch");
        foreach (var entry in zip.Entries)
        {
            using var bytes = new MemoryStream();
            using var stream = entry.Open();
            stream.CopyTo(bytes);
            Require(bytes.ToArray().AsSpan().SequenceEqual(entry.FullName == "manifest.json" ? manifest : files[entry.FullName]),
                entry.FullName);
        }
    }

}

static byte[] Pack(byte[] manifest, SortedDictionary<string, byte[]> files)
{
    using var buffer = new MemoryStream();
    using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true, Encoding.UTF8))
    {
        foreach (var (name, bytes) in files.Prepend(new KeyValuePair<string, byte[]>("manifest.json", manifest)))
        {
            var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
            entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            entry.ExternalAttributes = 0;
            using var stream = entry.Open();
            stream.Write(bytes);
        }
    }
    return buffer.ToArray();
}

static Process Git(params string[] args)
{
    var info = new ProcessStartInfo("git")
    {
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        StandardInputEncoding = new UTF8Encoding(false),
        UseShellExecute = false
    };
    info.ArgumentList.Add("--no-replace-objects");
    foreach (var arg in args) info.ArgumentList.Add(arg);
    return Process.Start(info)!;
}

static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

static string Resource(string name)
{
    using var reader = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("ArtifactPilot." + name)!);
    return reader.ReadToEnd().ReplaceLineEndings("\n");
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidDataException(message);
}
