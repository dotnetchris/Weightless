using System.Globalization;
using System.Text.Json;

namespace Weightless.Artifacts;

public sealed record Reference(string Path, string? Pointer = null);
public sealed record Column(string Label, string Pointer);
public sealed record Readout(string Title, Reference Evidence, Column[] Columns);
public sealed record Section(string Chapter, string Title, string Interpretation, Reference[] Evidence, Readout[]? Readouts = null);
public sealed record Synthesis(string? Provider, string? Model, string? SkillVersion, string? PromptSha256,
    string? Settings, string? Coverage);
public sealed record PresentationPlan(int Version, string Title, Section[] Sections, Synthesis? Synthesis = null);

internal sealed record Presentation(string Status, string? PlanSha256, PresentationPlan Plan);

internal static class Plans
{
    internal static Presentation Build(Artifact artifact, string? file, bool strict)
    {
        if (file is null)
        {
            Format.Require(!strict, "A presentation plan is required in strict-plan mode.", ArtifactError.Policy);
            return Baseline();
        }
        try
        {
            var plan = Format.ReadJson<PresentationPlan>(Format.ReadFile(file, Format.MaxPlan));
            Validate(artifact, plan);
            // A compact UTF-8 plan may grow when the HTML-safe encoder escapes non-ASCII text.
            var canonical = Format.Canonical(plan);
            Format.Require(canonical.Length <= Format.MaxPlan, "Encoded presentation plan exceeds format size limit.");
            return new Presentation("validated-plan", Format.Hash(canonical), plan);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArtifactException
            or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            var detail = error is ArtifactException known ? " " + known.Message : "";
            Format.Require(!strict, "Presentation plan was unavailable or failed validation." + detail, ArtifactError.Policy);
            return Baseline(error is IOException or UnauthorizedAccessException ? "plan-unavailable" : "plan-rejected");
        }
    }

    internal static Presentation Baseline(string status = "deterministic-baseline") =>
        new(status, null, new PresentationPlan(1, "Weightless experiment results", []));

    internal static void Validate(Artifact artifact, PresentationPlan plan)
    {
        Format.Require(plan.Version == 1 && Text(plan.Title, 140) && plan.Sections is { Length: <= 64 }, "Invalid plan header.");
        var chapters = Reader.Chapters(artifact).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        long valueCharacters = 0;
        foreach (var section in plan.Sections)
        {
            Format.Require(chapters.Contains(section.Chapter) && Text(section.Title, 160) &&
                Text(section.Interpretation, 1500) && section.Evidence is { Length: > 0 and <= 16 }
                && section.Readouts is not { Length: > 8 }, "Invalid plan section.");
            foreach (var evidence in section.Evidence) Resolve(artifact, evidence);
            foreach (var readout in section.Readouts ?? [])
            {
                Format.Require(Text(readout.Title, 120) && readout.Evidence.Pointer is not null &&
                    readout.Columns is { Length: > 0 and <= 12 }, "Invalid comparison readout.");
                var array = Resolve(artifact, readout.Evidence);
                Format.Require(array.ValueKind == JsonValueKind.Array && array.GetArrayLength() <= 128, "Invalid comparison row count.");
                foreach (var column in readout.Columns)
                {
                    Format.Require(Text(column.Label, 120) && column.Pointer is not null, "Invalid comparison column.");
                    foreach (var item in array.EnumerateArray())
                    {
                        var length = Pointer(item, column.Pointer!).GetRawText().Length;
                        Format.Require(length <= 1500 && (valueCharacters += length) <= Format.MaxManifest,
                            "Comparison value or cumulative readout size exceeds limit.");
                    }
                }
            }
        }
        if (plan.Synthesis is { } synthesis)
            Format.Require(new[] { synthesis.Provider, synthesis.Model, synthesis.SkillVersion, synthesis.Settings, synthesis.Coverage }
                .All(s => s is null || Text(s, 400)) && (synthesis.PromptSha256 is null || Format.Digest(synthesis.PromptSha256)),
                "Invalid synthesis provenance.");
    }

    internal static JsonElement Resolve(Artifact artifact, Reference reference)
    {
        var key = "evidence/" + reference.Path;
        Format.Require(artifact.Files.ContainsKey(key), "Presentation evidence path was not captured.");
        if (reference.Pointer is null) return default;
        Format.Require(Capture.MediaType(reference.Path) == "application/json", "A JSON Pointer requires JSON evidence.");
        using var document = JsonDocument.Parse(artifact.Files[key]);
        return Pointer(document.RootElement, reference.Pointer).Clone();
    }

    internal static JsonElement Pointer(JsonElement value, string pointer)
    {
        Format.Require(pointer.Length <= 512 && (pointer == "" || pointer.StartsWith('/')), "Invalid JSON Pointer.");
        if (pointer == "") return value;
        foreach (var segment in pointer[1..].Split('/'))
        {
            for (var i = 0; i < segment.Length; i++)
                if (segment[i] == '~')
                    Format.Require(++i < segment.Length && segment[i] is '0' or '1', "Invalid JSON Pointer escape.");
            var key = segment.Replace("~1", "/").Replace("~0", "~");
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var property)) value = property;
            else if (value.ValueKind == JsonValueKind.Array && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                && key == index.ToString(CultureInfo.InvariantCulture) && index < value.GetArrayLength()) value = value[index];
            else throw new ArtifactException(ArtifactError.Invalid, "Unresolved JSON Pointer.");
        }
        return value;
    }

    private static bool Text(string? text, int limit) => text is { Length: > 0 } && text.Length <= limit &&
        !text.Any(c => char.IsControl(c) && c is not '\n' and not '\t');
}
