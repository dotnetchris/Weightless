using System.Text;
using System.Text.Json;

namespace Weightless.Artifacts;

public sealed record Verification(Artifact Artifact, string HtmlSha256, string PresentationStatus, string? PlanSha256)
{
    internal Presentation? Reading { get; init; }
}

public static class Publication
{
    internal const string EnvelopeMarker = """<script id="weightless-envelope" type="application/json">""";
    internal const string PayloadMarker = """<script id="weightless-payload" type="application/octet-stream">""";
    internal const string PlanMarker = """<script id="weightless-reading" type="application/json">""";
    internal const string InertEnd = "</script>\n";
    internal const string ZipSlot = "<weightless-embedded-zip/>";
    internal const string CopySlot = "<weightless-embedded-copy/>";

    private sealed record Envelope(string Format, int Version, string PayloadEncoding, string PayloadMediaType,
        string PayloadSha256, int PayloadBytes);

    internal static string Frame(Artifact artifact, Presentation presentation)
    {
        var envelope = new Envelope("weightless.experiment", 1, "base64", "application/zip",
            artifact.PayloadSha256, artifact.PayloadBytes);
        return EnvelopeMarker + Format.Utf8.GetString(Format.Canonical(envelope)) + InertEnd
            + PayloadMarker + ZipSlot + InertEnd
            + PlanMarker + Format.Utf8.GetString(Format.Canonical(presentation)) + InertEnd;
    }

    internal static string CompleteHtml(string template, Artifact artifact)
    {
        // The copy template omits both its own representation and the large ZIP.
        // The browser can fill the same two slots for an exact offline HTML download.
        var zip = template.IndexOf(ZipSlot, StringComparison.Ordinal);
        var copy = template.IndexOf(CopySlot, StringComparison.Ordinal);
        return template[..zip] + artifact.EncodedArchive + template[(zip + ZipSlot.Length)..copy]
            + JsonSerializer.Serialize(template, Format.Json) + template[(copy + CopySlot.Length)..];
    }

    public static Verification Read(string path)
    {
        try
        {
            var bytes = Format.ReadFile(path, Format.MaxHtml);
            var html = Format.Utf8.GetString(bytes);
            Format.Require(html.StartsWith(Reader.Prefix + EnvelopeMarker, StringComparison.Ordinal), "Unrecognized HTML framing.");
            var offset = Reader.Prefix.Length;
            var envelope = Format.ReadJson<Envelope>(Format.Utf8.GetBytes(Next(EnvelopeMarker, 1024).ToString()));
            Format.Require(envelope is { Format: "weightless.experiment", Version: 1, PayloadEncoding: "base64",
                PayloadMediaType: "application/zip" } && envelope.PayloadBytes is > 0 and <= Format.MaxZip &&
                Format.Digest(envelope.PayloadSha256), "Unsupported envelope.");
            var base64Length = (envelope.PayloadBytes + 2) / 3 * 4;
            var encoded = Next(PayloadMarker, base64Length);
            Format.Require(encoded.Length == base64Length, "Payload length differs.", ArtifactError.Corrupt);
            var archive = Convert.FromBase64String(encoded.ToString());
            Format.Require(archive.Length == envelope.PayloadBytes &&
                Format.Hash(archive) == envelope.PayloadSha256, "Payload length or SHA-256 differs.", ArtifactError.Corrupt);
            var artifact = Artifact.ReadArchive(archive);
            var plan = Format.ReadJson<Presentation>(Format.Utf8.GetBytes(Next(PlanMarker, Format.MaxPlan + 1024).ToString()));
            Plans.Validate(artifact, plan.Plan);
            Format.Require(plan.Status == "validated-plan"
                ? plan.PlanSha256 == Format.Hash(Format.Canonical(plan.Plan))
                : plan.Status is "deterministic-baseline" or "plan-unavailable" or "plan-rejected" &&
                    Format.Canonical(plan).AsSpan().SequenceEqual(Format.Canonical(Plans.Baseline(plan.Status))),
                "Invalid presentation metadata.");
            Format.Require(html.AsSpan().SequenceEqual(Reader.Render(artifact, plan)), "HTML differs from canonical framing or renderer.");
            return new Verification(artifact, Format.Hash(bytes), plan.Status, plan.PlanSha256) { Reading = plan };

            ReadOnlySpan<char> Next(string marker, int limit)
            {
                Format.Require(html.AsSpan(offset).StartsWith(marker, StringComparison.Ordinal), "Missing or misplaced HTML data container.");
                offset += marker.Length;
                var available = Math.Min(html.Length - offset, limit + InertEnd.Length);
                var length = html.AsSpan(offset, available).IndexOf(InertEnd, StringComparison.Ordinal);
                Format.Require(length >= 0, "Missing or overlong HTML data terminator.");
                var result = html.AsSpan(offset, length);
                offset += length + InertEnd.Length;
                return result;
            }
        }
        catch (Exception error) when (error is JsonException or FormatException or DecoderFallbackException or EncoderFallbackException
            or ArgumentOutOfRangeException or NullReferenceException or OverflowException or InvalidOperationException)
        {
            throw new ArtifactException(ArtifactError.Invalid, "Malformed publication data.");
        }
    }

    public static Verification Write(Artifact artifact, string path, string? planFile = null, bool strictPlan = false,
        CancellationToken token = default)
    {
        var presentation = Plans.Build(artifact, planFile, strictPlan);
        var bytes = Render(artifact, presentation);
        Verification? verification = null;
        SafeFiles.WriteNew(path, bytes, p => verification = Read(p), token);
        return verification!;
    }

    public static byte[] TrustedReader(Verification verification) =>
        Render(verification.Artifact, verification.Reading ?? Plans.Baseline());

    public static void SaveVerified(Verification verification, string path, CancellationToken token = default) =>
        SafeFiles.WriteNew(path, TrustedReader(verification), p => Format.Require(Read(p).HtmlSha256 == verification.HtmlSha256,
            "The saved publication differs.", ArtifactError.Corrupt), token);

    private static byte[] Render(Artifact artifact, Presentation presentation)
    {
        var html = Reader.Render(artifact, presentation);
        Format.Require(Format.Utf8.GetByteCount(html) <= Format.MaxHtml, "Publication exceeds HTML size limit.");
        return Format.Utf8.GetBytes(html);
    }
}
