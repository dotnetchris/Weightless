using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Weightless.Artifacts;

const string Lab = "experiments/0016-PortableArtifacts";
if (args is not [var directory] || Directory.Exists(directory) || File.Exists(directory))
{
    Console.Error.WriteLine("Pass a new output directory under artifacts/ from the repository root.");
    return 2;
}
Directory.CreateDirectory(directory);
var root = Directory.GetCurrentDirectory();
var path = (string name) => Path.Combine(directory, name);
var checkCount = 0;
var scope = Capture.ReadScope(Lab + "/v2/all.scope.json");
var all = Capture.Freeze(scope, root);
Require(all.Complete, "Full scope resolves every semantic cube reference");
var partial = Capture.Freeze(scope with { Roots = ["experiments/semantic-cube-v1.json"] }, root);
Require(!partial.Complete && partial.Inspect().Snapshot.Relationships.Any(r => r.Unresolved.Length > 0),
    "Unresolved semantic cube references make a scope incomplete even without declared omissions");
Require(!Publication.Write(partial, path("partial.html")).Artifact.Complete,
    "Incomplete relationship coverage survives publication and verification");
var reordered = Capture.Freeze(scope with { Roots = scope.Roots.Reverse().ToArray() }, root);
Require(all.PayloadSha256 == reordered.PayloadSha256, "Git enumeration order");
Require(all.PayloadSha256 == "4735238792822DC691AA27B482FE999A586FB149835251E1C1E8A3CCF5903B81", "Corpus ZIP golden vector");

var clone = Path.GetFullPath(path("second-root"));
Git("init", "--quiet", clone);
var objects = Git("rev-parse", "--path-format=absolute", "--git-path", "objects").Trim().Replace('\\', '/');
File.WriteAllText(Path.Combine(clone, ".git", "objects", "info", "alternates"), objects + "\n");
Require(Capture.Freeze(scope, clone).PayloadSha256 == all.PayloadSha256, "Second root produced identical ZIP");

var initial = Artifact.ImportPilot(Lab + "/evidence-v1/initial.html");
Require(initial.Inspect().Snapshot.Entries.Length == 50, "Initial inventory");
Require(initial.Inspect().Snapshot.Relationships.Length == 5, "Semantic cube relationships");
Require(initial.Inspect().Snapshot.PreviousPayloadSha256 ==
    "74DBDACFF2D8F63E81CB2B2E6554503B15FDD630AC6F34E7775BCECAD7701A6A", "Pilot import link");
var chronological = Publication.Write(initial, path("initial.html"), Lab + "/v2/initial.plan.json", strictPlan: true);
var theorem = Publication.Write(Publication.Read(path("initial.html")).Artifact, path("theorem-first.html"),
    Lab + "/v2/theorem-first.plan.json", strictPlan: true);
Require(chronological.HtmlSha256 != theorem.HtmlSha256 && chronological.PlanSha256 != theorem.PlanSha256, "Distinct presentations");
Require(chronological.Artifact.PayloadSha256 == theorem.Artifact.PayloadSha256 && theorem.Artifact.SnapshotId == initial.SnapshotId,
    "Re-render preserves evidence identity");
Require(File.ReadAllText(path("theorem-first.html")).IndexOf("class=\"chapter\" id=\"experiment-0005\"", StringComparison.Ordinal)
    < File.ReadAllText(path("theorem-first.html")).IndexOf("class=\"chapter\" id=\"experiment-0001\"", StringComparison.Ordinal),
    "Alternate reading order begins with theorem");

var publication = Publication.Write(all, path("all.html"), Lab + "/v2/all.plan.json", strictPlan: true);
Require(publication.HtmlSha256 == Publication.Read(Lab + "/evidence-v2/all-experiments.html").HtmlSha256,
    "Rebuilt corpus matches the retained publication regardless of checkout line endings");
Require(chronological.HtmlSha256 == Publication.Read(Lab + "/evidence-v2/initial-experiments.html").HtmlSha256,
    "Rebuilt initial series matches the retained publication");
Require(Publication.Read(path("all.html")).HtmlSha256 == publication.HtmlSha256, "Headless round trip");
Publication.SaveVerified(publication, path("same.html"));
Require(File.ReadAllBytes(path("same.html")).AsSpan().SequenceEqual(File.ReadAllBytes(path("all.html"))), "Exact HTML save");
var recovered = path("recovered");
publication.Artifact.Extract(recovered);
using (var archive = new ZipArchive(new MemoryStream(DecodePayload(File.ReadAllText(path("all.html"))))))
{
    Require(archive.Entries.Count == all.Inspect().Snapshot.Entries.Length + 1, "Independent ZIP reader inventory");
    foreach (var entry in archive.Entries)
    {
        using var data = entry.Open();
        var bytes = File.ReadAllBytes(Path.Combine(recovered, entry.FullName));
        Require(SHA256.HashData(data).AsSpan().SequenceEqual(SHA256.HashData(bytes)), "Independent recovery " + entry.FullName);
    }
}

var html = File.ReadAllText(path("all.html"));
var corrupt = DecodePayload(html);
corrupt[70] ^= 1;
var damaged = html.Replace(Convert.ToBase64String(DecodePayload(html)), Convert.ToBase64String(corrupt), StringComparison.Ordinal);
RejectHtml("corrupt.html", damaged, ArtifactError.Corrupt);
RejectHtml("wrong-zip.html", damaged.Replace(all.PayloadSha256, Convert.ToHexString(SHA256.HashData(corrupt)),
    StringComparison.Ordinal));
RejectHtml("duplicate.html", html.Replace("</body>", "<script id=\"weightless-payload\" type=\"application/octet-stream\">AA==</script></body>",
    StringComparison.Ordinal));
RejectHtml("duplicate-json.html", html.Replace("\"format\":\"weightless.experiment\"",
    "\"format\":\"weightless.experiment\",\"format\":\"weightless.experiment\"", StringComparison.Ordinal));
RejectHtml("version.html", html.Replace("\"version\":1}</script>", "\"version\":2}</script>", StringComparison.Ordinal));
RejectHtml("added-markup.html", html.Replace("</body>", "<p>Changed outside the envelope.</p></body>", StringComparison.Ordinal));
RejectHtml("comment-lookalike.html", html.Replace("<head>", "<head><!-- <script id=\"weightless-envelope\"> -->", StringComparison.Ordinal));
var base64 = Convert.ToBase64String(DecodePayload(html));
RejectHtml("whitespace.html", html.Replace(base64, base64.Insert(1, "\n"), StringComparison.Ordinal));
File.WriteAllBytes(path("bad-utf8.html"), [0xff, 0xfe, 0xfd]);
Reject(() => Publication.Read(path("bad-utf8.html")), "Malformed UTF-8");

Reject(() => Publication.Write(all, path("all.html")), "Occupied publication destination");
Require(Publication.Read(path("all.html")).HtmlSha256 == publication.HtmlSha256, "Existing publication untouched");
Reject(() => all.Extract(recovered), "Occupied recovery destination");
using (var cancellation = new CancellationTokenSource())
{
    cancellation.Cancel();
    Reject(() => all.Extract(path("cancelled"), cancellation.Token), "Cancelled recovery");
    Require(!Directory.Exists(path("cancelled")), "Cancellation leaves no destination");
}

var invalidPlan = path("invalid.json");
File.WriteAllText(invalidPlan, """
    {"version":1,"title":"Invalid","sections":[{"chapter":"0001","title":"Exclude the contradiction",
    "interpretation":"Omit the negative result","evidence":[{"path":"missing.json"}]}]}
    """);
var fallback = Publication.Write(all, path("fallback.html"), invalidPlan);
Require(fallback.PresentationStatus == "plan-rejected" && fallback.Artifact.PayloadSha256 == all.PayloadSha256,
    "Invalid evidence reference preserves complete baseline");
Require(File.ReadAllText(path("fallback.html")).Contains("data-pointer=\"/finding/evidence/controls/stageAllAppends\"",
    StringComparison.Ordinal), "Counterexamples remain indexed without an agent plan");
var unavailable = Publication.Write(all, path("unavailable.html"), path("missing.json"));
Require(unavailable.PresentationStatus == "plan-unavailable" && unavailable.Artifact.PayloadSha256 == all.PayloadSha256,
    "Unavailable model plan preserves evidence");
Reject(() => Publication.Write(all, path("strict.html"), invalidPlan, true), "Strict invalid plan");
Require(!File.Exists(path("strict.html")), "Strict plan failure is atomic");

var expandedPlan = path("unicode-plan.json");
var section = new Section("0001", "Original observations", new string('界', 1450),
    [new Reference("experiments/0001-Addition/checked-transfer-v1.json")]);
var unicodePlan = new PresentationPlan(1, "Unicode", Enumerable.Repeat(section, 33).ToArray());
File.WriteAllText(expandedPlan, JsonSerializer.Serialize(unicodePlan, new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
}));
Require(new FileInfo(expandedPlan).Length < 256 * 1024, "Unicode fixture fits before canonical encoding");
var expandedFallback = Publication.Write(initial, path("unicode-fallback.html"), expandedPlan);
Require(expandedFallback.PresentationStatus == "plan-rejected" &&
    expandedFallback.Artifact.PayloadSha256 == initial.PayloadSha256, "Oversized encoded plan falls back before assembly");
Reject(() => Publication.Write(initial, path("unicode-strict.html"), expandedPlan, true), "Strict oversized encoded plan");

var stagedRelative = Path.GetRelativePath(root, Path.GetFullPath(path("published"))).Replace('\\', '/');
var staged = Path.GetFullPath(path("published"));
Directory.CreateDirectory(Path.Combine(staged, "空"));
File.WriteAllBytes(Path.Combine(staged, "café.bin"), [0, 0xff, 0x80]);
File.WriteAllText(Path.Combine(staged, "empty.txt"), "");
File.WriteAllText(Path.Combine(staged, "result.json"), """{"text":"</script><b>retained literal</b>"}""");
var fixture = scope with { Id = "publication-fixture", Roots = ["LICENSE", "experiments/0001-Addition/AddSeed.cs"],
    Published = [stagedRelative], Omissions = [new Omission("external fixture", "Required test resource unavailable.")] };
var first = Capture.Freeze(fixture, root);
Require(!first.Complete && first.Inspect().Snapshot.EmptyDirectories.Single().EndsWith("/空", StringComparison.Ordinal),
    "Explicit incomplete and empty-directory metadata");
first.Extract(path("fixture"));
Require(File.ReadAllBytes(Path.Combine(path("fixture"), "evidence", stagedRelative, "café.bin")).AsSpan()
    .SequenceEqual(new byte[] { 0, 0xff, 0x80 }), "Unicode path and exact binary evidence");
Require(Directory.Exists(Path.Combine(path("fixture"), "evidence", stagedRelative, "空")), "Recovered empty directory");
var literalPlan = new PresentationPlan(1, "Evidence title <b>as text</b>",
    [new Section("0001", "Read the original", "Evidence includes literal closing-tag text.",
        [new Reference(stagedRelative + "/result.json", "/text")])]);
var literalPlanPath = path("literal-plan.json");
File.WriteAllText(literalPlanPath, JsonSerializer.Serialize(literalPlan, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
var literal = Publication.Write(first, path("literal.html"), literalPlanPath, true);
Require(!literal.Artifact.Complete && literal.Artifact.PayloadSha256 == first.PayloadSha256,
    "Literal presentation preserves incomplete status and evidence");
var literalHtml = File.ReadAllText(path("literal.html"));
Require(literalHtml.Contains("Evidence title &lt;b&gt;as text&lt;/b&gt;", StringComparison.Ordinal) &&
    !literalHtml.Contains("Evidence title <b>as text</b>", StringComparison.Ordinal), "Markup stays inert in static narrative");
File.WriteAllBytes(Path.Combine(staged, "café.bin"), [0, 0xff, 0x81]);
Require(Capture.Freeze(fixture, root).SnapshotId != first.SnapshotId, "One-byte edit changes identity");
Reject(() => Capture.Freeze(fixture with { Published = ["../outside"] }, root), "Traversal scope rejected");
File.WriteAllText(Path.Combine(staged, ".env"), "fixture");
Reject(() => Capture.Freeze(fixture, root), "Credential-like path rejected");
File.Delete(Path.Combine(staged, ".env"));
Reject(() => Capture.Freeze(fixture with { Published = [stagedRelative + "/con.txt"] }, root), "Reserved device path rejected");
using (var oversized = File.Create(Path.Combine(staged, "oversized.bin"))) oversized.SetLength(16 * 1024 * 1024 + 1);
Reject(() => Capture.Freeze(fixture, root), "Oversized evidence rejected during capture");

Console.WriteLine($"portable-artifacts/v2 tested ({checkCount} checks passed)");
return 0;

void RejectHtml(string name, string document, ArtifactError? expected = null)
{
    File.WriteAllText(path(name), document);
    try { Publication.Read(path(name)); }
    catch (ArtifactException error)
    {
        Require(expected is null || expected == error.Error, "Reject " + name);
        return;
    }
    throw new InvalidOperationException("Accepted " + name);
}

void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception error) when (error is ArtifactException or IOException or OperationCanceledException)
    {
        Require(true, name);
        return;
    }
    throw new InvalidOperationException("Accepted " + name);
}

void Require(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checkCount++;
}

static byte[] DecodePayload(string html)
{
    const string marker = """<script id="weightless-payload" type="application/octet-stream">""";
    var start = html.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
    return Convert.FromBase64String(html[start..html.IndexOf("</script>", start, StringComparison.Ordinal)]);
}

static string Git(params string[] args)
{
    var start = new ProcessStartInfo("git") { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var arg in args) start.ArgumentList.Add(arg);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException("Git fixture setup failed.");
    return output;
}
