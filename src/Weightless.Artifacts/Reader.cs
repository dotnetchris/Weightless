using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Weightless.Artifacts;

internal sealed record Chapter(string Id, string Name, Entry[] Entries);

internal static class Reader
{
    private static readonly string Css = Resource("Reader.css");
    private static readonly string Script = Resource("Reader.js");

    internal static readonly string Prefix = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        """.ReplaceLineEndings("\n") + "\n" + $"""
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'sha256-{Hash(Script)}'; style-src 'sha256-{Hash(Css)}'; base-uri 'none'; form-action 'none'; frame-src 'none'; object-src 'none'; worker-src 'none'">
        """ + "\n";

    internal static Chapter[] Chapters(Artifact artifact) => artifact.Snapshot.Entries
        .Select(e => (Entry: e, Parts: e.OriginalPath.Split('/')))
        .Where(p => p.Parts.Length >= 3 && p.Parts[0] == "experiments" && p.Parts[1].Length > 5 && p.Parts[1][4] == '-' &&
            p.Parts[1][..4].All(char.IsAsciiDigit))
        .GroupBy(p => p.Parts[1], StringComparer.Ordinal)
        .Select(g => new Chapter(g.Key[..4], DisplayName(g.Key[5..]), g.Select(p => p.Entry).ToArray()))
        .OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();

    internal static string Render(Artifact artifact, Presentation presentation)
    {
        var snapshot = artifact.Snapshot;
        var plan = presentation.Plan;
        var html = new StringBuilder(Prefix).Append(Publication.Frame(artifact, presentation))
            .Append("<script id=\"weightless-publication-copy\" type=\"application/json\">").Append(Publication.CopySlot)
            .Append(Publication.InertEnd)
            .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>")
            .Append(H(plan.Title)).Append(" · Weightless</title><style>").Append(Css).Append("</style>\n</head>\n<body>\n");
        var chapters = Chapters(artifact);
        var entries = snapshot.Entries.ToDictionary(e => e.OriginalPath, StringComparer.Ordinal);

        html.Append("""
            <a class="skip" href="#main">Skip to results</a>
            <nav aria-label="Publication"><a href="#main" class="brand">Weightless / Lab records</a>
            <a href="#results">Results</a><a href="#relations">Relationships</a><a href="#files">Evidence</a><a href="#replay">Reproduce</a></nav>
            <main id="main"><header class="hero"><div><p class="eyebrow">Retained experiment evidence</p><h1>
            """.ReplaceLineEndings("\n")).Append(H(plan.Title)).Append("</h1><p>Compare what each experiment measured, what the caller observed, and which claims the evidence defeated.</p></div>")
            .Append("<dl class=\"stats\"><div><dt>Experiments</dt><dd>").Append(Number(chapters.Length))
            .Append("</dd></div><div><dt>Evidence files</dt><dd>").Append(Number(entries.Count))
            .Append("</dd></div><div><dt>Declared evidence</dt><dd>").Append(artifact.Complete ? "Complete" : "Incomplete")
            .Append("</dd></div></dl></header>\n");
        html.Append("<section id=\"results\"><h2>Experiment index</h2><div class=\"chapter-index\">");
        foreach (var chapter in chapters)
            html.Append("<a href=\"#experiment-").Append(chapter.Id).Append("\"><span>").Append(chapter.Id)
                .Append("</span>").Append(H(chapter.Name)).Append("</a>");
        html.Append("</div></section>\n");

        var presented = plan.Sections.Select(s => s.Chapter).Distinct(StringComparer.Ordinal).ToList();
        var byChapter = chapters.ToDictionary(c => c.Id, StringComparer.Ordinal);
        foreach (var id in presented.Concat(chapters.Select(c => c.Id)).Distinct(StringComparer.Ordinal))
        {
            var chapter = byChapter[id];
            html.Append("<section class=\"chapter\" id=\"experiment-").Append(id)
                .Append("\"><h2><span>").Append(id).Append("</span> ").Append(H(chapter.Name)).Append("</h2>");
            foreach (var section in plan.Sections.Where(s => s.Chapter == id))
            {
                html.Append("<article><h3>").Append(H(section.Title)).Append("</h3><p><small>Interpretation</small> ")
                    .Append(H(section.Interpretation)).Append("</p><ul class=\"references\">");
                foreach (var reference in section.Evidence)
                    html.Append("<li>").Append(Link(reference.Path, null, reference.Pointer)).Append("</li>");
                html.Append("</ul>");
                if (section.Readouts is { Length: > 0 })
                {
                    html.Append("<div class=\"readouts\">");
                    foreach (var readout in section.Readouts)
                    {
                        html.Append("<div class=\"readout\">");
                        Table(readout);
                        html.Append("</div>");
                    }
                    html.Append("</div>");
                }
                html.Append("</article>");
            }

            RouteResults(chapter.Entries);
            html.Append("<details><summary>Browse ").Append(Number(chapter.Entries.Length)).Append(" chapter files</summary><ul class=\"references\">");
            foreach (var entry in chapter.Entries)
                html.Append("<li>").Append(Link(entry.OriginalPath)).Append("</li>");
            html.Append("</ul></details></section>\n");
        }

        if (snapshot.Published.Length != 0)
        {
            html.Append("<section id=\"runs\"><h2>Published run outputs</h2>");
            RouteResults(snapshot.Entries.Where(e => e.Revision is null));
            html.Append("</section>");
        }
        html.Append("<section id=\"relations\"><h2>Recorded relationships</h2>");
        if (snapshot.Relationships.Length == 0) html.Append("<p>No semantic cube relationships in this scope.</p>");
        foreach (var relationship in snapshot.Relationships)
        {
            html.Append("<article><h3>").Append(H(relationship.Id)).Append("</h3><p><small>").Append(H(relationship.Status))
                .Append("</small> ").Append(H(relationship.Contract)).Append("</p>");
            if (relationship.Parent is not null) html.Append("<p>Parent · ").Append(H(relationship.Parent)).Append("</p>");
            if (relationship.Unresolved.Length != 0)
                html.Append("<p>Unresolved · ").Append(H(string.Join(", ", relationship.Unresolved))).Append("</p>");
            html.Append("<ul class=\"references\">");
            foreach (var path in relationship.Evidence.Where(entries.ContainsKey))
                html.Append("<li>").Append(Link(path)).Append("</li>");
            html.Append("</ul></article>");
        }
        html.Append("""
            </section>
            <section id="files"><h2>Evidence explorer</h2>
            <div id="controls" hidden><label for="filter">Find a file</label>
            <input id="filter" type="search" placeholder="Filter by original path"><span id="count" aria-live="polite"></span>
            <button type="button" id="zip">Download ZIP</button><button type="button" id="save-html">Download HTML</button></div>
            <div class="explorer"><ul id="inventory" aria-label="Archive files"><li>
            """.ReplaceLineEndings("\n")).Append(Link("manifest.json")).Append("</li>");
        foreach (var entry in snapshot.Entries)
            html.Append("<li>").Append(Link(entry.OriginalPath)).Append("</li>");
        html.Append("""
            </ul><div><h3 id="filename" tabindex="-1">Original files</h3><p id="identity"></p>
            <button type="button" id="save" hidden>Download selected file</button>
            <pre id="source" tabindex="0">Choose a path to read its contents.</pre></div></div>
            </section>
            <section id="replay"><h2>Reproduce and verify</h2>
            <p>Open the HTML as text. Decode the standard padded base64 in <code>weightless-payload</code> into a ZIP.
            Compare its length and SHA-256 with the envelope and a trusted external digest. Inspect <code>manifest.json</code>
            and verify each listed file before recovering it into a fresh directory.</p>
            <dl class="provenance">
            """.ReplaceLineEndings("\n"));
        Meta("Snapshot ID", artifact.SnapshotId);
        Meta("ZIP SHA-256", artifact.PayloadSha256);
        Meta("ZIP bytes", Number(artifact.PayloadBytes));
        Meta("Source revision", snapshot.Revision ?? "Unknown");
        Meta("Presentation", presentation.Status);
        Meta("Plan SHA-256", presentation.PlanSha256 ?? "Unavailable");
        if (plan.Synthesis is { } synthesis)
        {
            Meta("Provider", synthesis.Provider ?? "Unknown");
            Meta("Model", synthesis.Model ?? "Unknown");
            Meta("Skill version", synthesis.SkillVersion ?? "Unknown");
            Meta("Prompt SHA-256", synthesis.PromptSha256 ?? "Unknown");
            Meta("Settings", synthesis.Settings ?? "Unknown");
            Meta("Coverage", synthesis.Coverage ?? "Unknown");
        }
        if (snapshot.PreviousPayloadSha256 is not null) Meta("Related payload SHA-256", snapshot.PreviousPayloadSha256);
        html.Append("</dl>");
        if (snapshot.Reproduction.Length != 0)
        {
            html.Append("<h3>Replay commands</h3><p>Run from the recovered evidence root after reviewing the archived sources.</p><pre>")
                .Append(H(string.Join('\n', snapshot.Reproduction))).Append("</pre>");
        }
        foreach (var dependency in snapshot.Dependencies)
            html.Append("<p><strong>").Append(H(dependency.Name)).Append(" ").Append(H(dependency.Version ?? ""))
                .Append("</strong> · ").Append(H(dependency.Effect)).Append(" <code>").Append(H(dependency.Retrieval)).Append("</code></p>");
        foreach (var omission in snapshot.Omissions)
            html.Append("<p><strong>Omitted scope · ").Append(H(omission.Scope)).Append("</strong> ").Append(H(omission.Reason)).Append("</p>");
        if (entries.ContainsKey("LICENSE")) html.Append("<p>").Append(Link("LICENSE", "Weightless license")).Append("</p>");
        html.Append("</section></main>\n<script>").Append(Script).Append("</script>\n</body>\n</html>\n");
        return Publication.CompleteHtml(html.ToString(), artifact);

        void Meta(string label, string value) => html.Append("<dt>").Append(H(label)).Append("</dt><dd>").Append(H(value)).Append("</dd>");

        void RouteResults(IEnumerable<Entry> source)
        {
            var claims = source.Select(e => Claim(artifact.Files[e.ArchivePath], e.OriginalPath)).OfType<Result>().ToArray();
            if (claims.Length == 0) return;
            html.Append("<div class=\"table-wrap\" tabindex=\"0\"><table><caption>Retained route results</caption><thead><tr><th scope=\"col\">Route</th><th scope=\"col\">Verdict</th><th scope=\"col\">Checks</th><th scope=\"col\">Claim</th><th scope=\"col\">Evidence</th></tr></thead><tbody>");
            foreach (var claim in claims)
                html.Append("<tr><th scope=\"row\">").Append(H(claim.Route)).Append("</th><td>").Append(H(claim.Verdict))
                    .Append("</td><td>").Append(H(claim.Checks)).Append("</td><td>").Append(H(claim.Statement))
                    .Append("</td><td>").Append(Link(claim.Path, "Record", claim.Pointer)).Append("</td></tr>");
            html.Append("</tbody></table></div>");
            if (!claims.Any(c => c.Controls.Length != 0)) return;
            html.Append("<details><summary>Recorded controls and counterexamples</summary><ul class=\"references\">");
            foreach (var claim in claims)
                foreach (var control in claim.Controls)
                    html.Append("<li>").Append(H(claim.Route)).Append(" · ").Append(Link(claim.Path, control.Label, control.Pointer)).Append("</li>");
            html.Append("</ul></details>");
        }

        void Table(Readout readout)
        {
            var rows = Plans.Resolve(artifact, readout.Evidence);
            html.Append("<div class=\"table-wrap\" tabindex=\"0\"><table><caption>").Append(H(readout.Title))
                .Append("</caption><thead><tr>");
            foreach (var column in readout.Columns) html.Append("<th scope=\"col\">").Append(H(column.Label)).Append("</th>");
            html.Append("</tr></thead><tbody>");
            foreach (var row in rows.EnumerateArray())
            {
                html.Append("<tr>");
                foreach (var column in readout.Columns)
                {
                    var value = Plans.Pointer(row, column.Pointer);
                    var display = value.ValueKind == JsonValueKind.String && !value.GetString()!.Any(char.IsControl)
                        ? value.GetString()! : value.GetRawText();
                    html.Append("<td>").Append(H(display))
                        .Append("</td>");
                }
                html.Append("</tr>");
            }
            html.Append("</tbody></table></div><p class=\"source-link\">")
                .Append(Link(readout.Evidence.Path, "Open the underlying rows", readout.Evidence.Pointer)).Append("</p>");
        }
    }

    private sealed record Control(string Label, string Pointer);
    private sealed record Result(string Path, string? Pointer, string Route, string Verdict, string Checks, string Statement, Control[] Controls);

    private static Result? Claim(byte[] bytes, string path)
    {
        if (!path.EndsWith(".json", StringComparison.Ordinal) || !path.EndsWith("/result.json", StringComparison.Ordinal) &&
            !path.EndsWith("/checked-transfer-v1.json", StringComparison.Ordinal)) return null;
        JsonDocument document;
        try { document = JsonDocument.Parse(bytes); }
        catch (JsonException)
        {
            return new Result(path, null, Path.GetFileName(path), "Unreadable", "Unknown", "Retained bytes could not be read as JSON.", []);
        }
        using var retained = document;
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        var hasFinding = root.TryGetProperty("finding", out var finding) && finding.ValueKind == JsonValueKind.Object;
        if (!hasFinding) finding = root;
        var verdict = Field(finding, "verdict");
        var controls = hasFinding && finding.TryGetProperty("evidence", out var evidence)
            ? Controls(evidence, "/finding/evidence").ToArray() : [];
        return verdict is null ? null : new Result(path, hasFinding ? "/finding" : "",
            Field(root, "route") ?? Field(root, "experiment") ?? Path.GetFileName(path), verdict,
            finding.TryGetProperty("checksPassed", out var pass) ? pass.GetRawText() : "Unknown",
            Field(finding, "claim") ?? "See the retained record.", controls);
    }

    private static IEnumerable<Control> Controls(JsonElement evidence, string pointer)
    {
        if (evidence.ValueKind != JsonValueKind.Object) yield break;
        foreach (var field in evidence.EnumerateObject())
        {
            if (field.Value.ValueKind == JsonValueKind.Null) continue;
            var path = pointer + "/" + EscapePointerSegment(field.Name);
            if (field.Name is "inventory" or "result")
            {
                foreach (var control in Controls(field.Value, path)) yield return control;
            }
            else if (field.Name is "controls" or "historicalControls" or "branchControl" ||
                field.Name.Contains("counterexample", StringComparison.OrdinalIgnoreCase) ||
                field.Name.StartsWith("first", StringComparison.Ordinal) &&
                (field.Name.EndsWith("Failure", StringComparison.Ordinal) ||
                    field.Name.EndsWith("Disagreement", StringComparison.Ordinal) ||
                    field.Name.EndsWith("Discrepancy", StringComparison.Ordinal)))
            {
                if (field.Name == "controls" && field.Value.ValueKind == JsonValueKind.Object)
                    foreach (var item in field.Value.EnumerateObject())
                        yield return new Control(DisplayName(item.Name), path + "/" + EscapePointerSegment(item.Name));
                else yield return new Control(DisplayName(field.Name), path);
            }
        }
    }

    private static string EscapePointerSegment(string name) => name.Replace("~", "~0").Replace("/", "~1");

    private static string? Field(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Link(string path, string? label = null, string? pointer = null) =>
        $"<a href=\"#files\" data-path=\"{H(path)}\"{(pointer is null ? "" : $" data-pointer=\"{H(pointer)}\"")}>{H(label ?? path)}</a>";

    private static string H(string text) => WebUtility.HtmlEncode(text);
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Hash(string value) => Convert.ToBase64String(SHA256.HashData(Format.Utf8.GetBytes(value)));

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(Reader).Assembly.GetManifestResourceStream("Weightless.Artifacts." + name)!);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private static string DisplayName(string slug)
    {
        var title = new StringBuilder();
        for (var i = 0; i < slug.Length; i++)
        {
            if (i != 0 && char.IsUpper(slug[i]) && char.IsLower(slug[i - 1])) title.Append(' ');
            title.Append(slug[i]);
        }
        return title.ToString();
    }
}
