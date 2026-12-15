using System.Security.Cryptography;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Weightless.Artifacts;

public enum ArtifactError { Invalid = 1, Corrupt = 3, Policy = 4 }

public sealed class ArtifactException(ArtifactError error, string message) : Exception(message)
{
    public ArtifactError Error { get; } = error;
}

internal static class Format
{
    internal const int MiB = 1024 * 1024;
    internal const int MaxHtml = 64 * MiB, MaxZip = 40 * MiB, MaxFile = 16 * MiB;
    internal const int MaxManifest = 4 * MiB, MaxEntries = 4096, MaxPlan = 256 * 1024;
    internal static readonly UTF8Encoding Utf8 = new(false, true);
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 48
    };

    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static void Require([DoesNotReturnIf(false)] bool condition, string message, ArtifactError error = ArtifactError.Invalid)
    {
        if (!condition) throw new ArtifactException(error, message);
    }

    internal static T ReadJson<T>(ReadOnlyMemory<byte> bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = Json.MaxDepth });
        Canonical(document.RootElement);
        return document.RootElement.Deserialize<T>(Json) ?? throw new JsonException("Missing JSON object.");
    }

    internal static byte[] Canonical<T>(T value) => Canonical(JsonSerializer.SerializeToElement(value, Json));

    internal static byte[] Canonical(JsonElement value)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) Write(value, writer);
        return buffer.ToArray();
    }

    private static void Write(JsonElement value, Utf8JsonWriter writer)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                string? last = null;
                foreach (var property in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    Require(property.Name != last, "Duplicate JSON property.");
                    last = property.Name;
                    writer.WritePropertyName(property.Name);
                    Write(property.Value, writer);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) Write(item, writer);
                writer.WriteEndArray();
                break;
            case JsonValueKind.Number:
                Require(value.TryGetInt64(out long n), "Format JSON requires signed 64-bit integers.");
                writer.WriteNumberValue(n);
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    internal static byte[] ReadFile(string path, int limit)
    {
        using var file = File.OpenRead(path);
        Require(file.Length <= limit, "Input exceeds format size limit.");
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        Require(file.ReadByte() < 0, "Input changed while being read.");
        return bytes;
    }

    internal static bool Digest(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    internal static void PathName(string path)
    {
        Require(path.Length != 0 && Utf8.GetByteCount(path) <= 512 && path.IsNormalized(NormalizationForm.FormC),
            "Invalid path length or Unicode normalization.");
        foreach (var segment in path.Split('/'))
        {
            Require(segment.Length > 0 && segment is not ("." or "..") && !segment.EndsWith(' ') &&
                !segment.EndsWith('.') && !segment.Any(c => char.IsControl(c) || "<>:\"\\|?*".Contains(c)), "Unsafe path segment.");
            var stem = segment.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            Require(stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$") &&
                !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3])),
                "Reserved device name.");
        }
    }

    internal static void PathSet(IEnumerable<string> files, IEnumerable<string> directories)
    {
        var seen = new Dictionary<string, (string Path, bool Directory)>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in files) Add(path, false, false);
        foreach (var path in directories) Add(path, true, false);

        void Add(string path, bool directory, bool implicitParent)
        {
            PathName(path);
            if (seen.TryGetValue(path, out var prior))
            {
                Require(prior == (path, true) && implicitParent, "Duplicate or conflicting archive path.");
                return;
            }
            seen.Add(path, (path, directory));
            var slash = path.LastIndexOf('/');
            if (slash >= 0) Add(path[..slash], true, true);
        }
    }
}
