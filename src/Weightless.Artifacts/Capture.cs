using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Weightless.Artifacts;

public static class Capture
{
    public static Scope ReadScope(string path) => Format.ReadJson<Scope>(Format.ReadFile(path, Format.MaxPlan));

    public static Artifact Freeze(Scope scope, string repository, CancellationToken cancellationToken = default)
    {
        Format.Require(scope.Version == 1 && scope.Id is { Length: > 0 and <= 100 } &&
            scope.Revision is { Length: 40 or 64 } && scope.Revision.All(Uri.IsHexDigit) &&
            scope.Roots is { Length: > 0 }, "Scope requires version, identity, full commit and roots.");
        var roots = scope.Roots.Order(StringComparer.Ordinal).ToArray();
        var published = (scope.Published ?? []).Order(StringComparer.Ordinal).ToArray();
        foreach (var path in roots.Concat(published)) ReviewPath(path);
        repository = Path.GetFullPath(repository);
        SafeFiles.CheckAncestors(repository);
        string commit = GitText(repository, cancellationToken, "rev-parse", "--verify", scope.Revision + "^{commit}").Trim();
        Format.Require(string.Equals(commit, scope.Revision, StringComparison.OrdinalIgnoreCase),
            "The declared revision must be a commit.");
        var blobs = ReadGit(repository, commit, roots, cancellationToken);
        var staged = ReadPublished(repository, published, cancellationToken);
        if (published.Length != 0)
        {
            var check = ReadPublished(repository, published, cancellationToken);
            Format.Require(check.Empty.SequenceEqual(staged.Empty) && check.Files.Keys.SequenceEqual(staged.Files.Keys) &&
                staged.Files.All(p => p.Value.AsSpan().SequenceEqual(check.Files[p.Key])),
                "Published evidence changed during capture.", ArtifactError.Policy);
        }

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var entries = new List<Entry>();
        foreach (var (path, bytes) in blobs) Add(path, bytes, commit);
        foreach (var (path, bytes) in staged.Files) Add(path, bytes, null);
        var snapshot = new Snapshot(scope.Id, commit, roots, published, staged.Empty, (scope.Dependencies ?? [])
            .OrderBy(d => d.Name, StringComparer.Ordinal).ToArray(), (scope.Omissions ?? [])
            .OrderBy(o => o.Scope, StringComparer.Ordinal).ToArray(), scope.Reproduction ?? [],
            ReadCube(files), scope.PreviousPayloadSha256, entries.OrderBy(e => e.ArchivePath, StringComparer.Ordinal).ToArray());
        return Artifact.Create(snapshot, files);

        void Add(string path, byte[] bytes, string? revision)
        {
            var archivePath = "evidence/" + path;
            Format.Require(files.TryAdd(archivePath, bytes), "Overlapping Git and published paths.");
            entries.Add(new Entry(archivePath, path, "file", Role(path), bytes.Length, Format.Hash(bytes), MediaType(path), revision));
        }
    }

    private static void ReviewPath(string path)
    {
        Format.PathName(path);
        foreach (var part in path.Split('/'))
        {
            var name = part.ToLowerInvariant();
            Format.Require(name is not (".git" or ".codex-attachments" or ".aws" or ".ssh" or ".npmrc" or ".netrc"
                or "credentials" or "credentials.json" or "secrets.json" or "id_rsa" or "id_ed25519") &&
                !name.StartsWith(".env", StringComparison.Ordinal) &&
                Path.GetExtension(name) is not (".pem" or ".key" or ".pfx" or ".p12"),
                "Scope contains a private or credential-like path.", ArtifactError.Policy);
        }
    }

    private static SortedDictionary<string, byte[]> ReadGit(string root, string revision, string[] paths, CancellationToken token)
    {
        var tree = GitText(root, token, "ls-tree", ["-rz", "--full-tree", revision, "--", .. paths]);
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        using var batch = Git(root, "cat-file", "--batch");
        using var registration = token.Register(() => Stop(batch));
        var input = batch.StandardInput;
        var output = batch.StandardOutput.BaseStream;
        long total = 0;
        try
        {
            foreach (var line in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                token.ThrowIfCancellationRequested();
                var tab = line.IndexOf('\t');
                Format.Require(tab > 0, "Malformed Git tree.");
                var header = line[..tab].Split(' ');
                Format.Require(header is ["100644" or "100755", "blob", _], "Git tree contains a link or unsupported entry.",
                    ArtifactError.Policy);
                var path = line[(tab + 1)..];
                ReviewPath(path);
                Format.Require(files.Count < Format.MaxEntries - 1, "Too many Git entries.");
                input.Write(header[2] + "\n");
                input.Flush();
                var response = ReadGitHeader(output).Split(' ');
                Format.Require(response is [_, "blob", _] && response[0] == header[2] &&
                    int.TryParse(response[2], NumberStyles.None, CultureInfo.InvariantCulture, out _), "Missing Git blob.");
                var size = int.Parse(response[2], CultureInfo.InvariantCulture);
                Format.Require(size <= Format.MaxFile && (total += size) <= Format.MaxZip, "Git evidence exceeds format size limit.");
                var bytes = new byte[size];
                output.ReadExactly(bytes);
                Format.Require(output.ReadByte() == '\n', "Truncated Git blob.");
                files.Add(path, bytes);
            }
            input.Close();
            batch.WaitForExit();
            Format.Require(batch.ExitCode == 0, "Unable to read pinned Git blobs.");
        }
        finally { Stop(batch); }
        foreach (var path in paths)
            Format.Require(files.Keys.Any(k => k == path || k.StartsWith(path + "/", StringComparison.Ordinal)), "Declared Git root unavailable.");
        return files;
    }

    private static string ReadGitHeader(Stream output)
    {
        Span<byte> header = stackalloc byte[160];
        for (var i = 0; i < header.Length; i++)
        {
            var b = output.ReadByte();
            if (b == '\n') return Format.Utf8.GetString(header[..i]);
            Format.Require(b >= 0, "Truncated Git blob header.");
            header[i] = (byte)b;
        }
        throw new ArtifactException(ArtifactError.Invalid, "Overlong Git blob header.");
    }

    private static string GitText(string root, CancellationToken token, string command, params string[] args)
    {
        using var git = Git(root, [command, .. args]);
        using var registration = token.Register(() => Stop(git));
        var buffer = new byte[8192];
        using var output = new MemoryStream();
        try
        {
            var stream = git.StandardOutput.BaseStream;
            int length;
            while ((length = stream.Read(buffer)) != 0)
            {
                Format.Require(output.Length + length <= Format.MaxManifest, "Git inventory exceeds format size limit.");
                output.Write(buffer, 0, length);
            }
            git.WaitForExit();
            token.ThrowIfCancellationRequested();
            Format.Require(git.ExitCode == 0, "Unable to enumerate the pinned Git tree.");
            return Format.Utf8.GetString(output.ToArray());
        }
        finally { Stop(git); }
    }

    private static Process Git(string root, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardInput = true, RedirectStandardError = true, StandardInputEncoding = Format.Utf8
        };
        foreach (var argument in new[] { "--no-replace-objects", "--literal-pathspecs" }.Concat(arguments))
            start.ArgumentList.Add(argument);
        var process = Process.Start(start)!;
        process.BeginErrorReadLine();
        return process;
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
    }

    private static (SortedDictionary<string, byte[]> Files, string[] Empty) ReadPublished(string repository,
        string[] roots, CancellationToken token)
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var empty = new SortedSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var root in roots) Visit(root);
        return (files, empty.ToArray());

        void Visit(string path)
        {
            token.ThrowIfCancellationRequested();
            ReviewPath(path);
            Format.Require(!path.Split('/').Any(p => p.StartsWith('.')), "Staging or hidden path in published evidence.",
                ArtifactError.Policy);
            Format.Require(files.Count + empty.Count < Format.MaxEntries - 1, "Too many published entries.");
            var fullPath = Path.Combine(repository, path);
            SafeFiles.CheckAncestors(fullPath);
            if (File.GetAttributes(fullPath).HasFlag(FileAttributes.Directory))
            {
                var children = Directory.EnumerateFileSystemEntries(fullPath).GetEnumerator();
                using (children)
                {
                    if (!children.MoveNext()) empty.Add(path);
                    else do { Visit(path + "/" + Path.GetFileName(children.Current)); } while (children.MoveNext());
                }
            }
            else
            {
                var bytes = Format.ReadFile(fullPath, Format.MaxFile);
                Format.Require((total += bytes.Length) <= Format.MaxZip, "Published evidence exceeds format size limit.");
                files.Add(path, bytes);
            }
        }
    }

    internal static Relationship[] ReadCube(IReadOnlyDictionary<string, byte[]> files)
    {
        try { return ParseCube(files); }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            throw new ArtifactException(ArtifactError.Invalid, "Malformed semantic cube.");
        }
    }

    private static Relationship[] ParseCube(IReadOnlyDictionary<string, byte[]> files)
    {
        if (!files.TryGetValue("evidence/experiments/semantic-cube-v1.json", out var bytes)) return [];
        using var document = JsonDocument.Parse(bytes);
        var cube = document.RootElement;
        Format.Require(cube.GetProperty("version").GetInt32() == 1, "Unsupported semantic cube version.");
        var graphs = cube.GetProperty("graphs").EnumerateArray().ToDictionary(g => g.GetProperty("id").GetString()!,
            g => "experiments/" + g.GetProperty("artifact").GetString(), StringComparer.Ordinal);
        return cube.GetProperty("relationships").EnumerateArray().Select(r =>
        {
            var evidence = r.GetProperty("evidence").EnumerateArray().Select(e => "experiments/" + e.GetString()).ToArray();
            var ids = r.GetProperty("graphs").EnumerateArray().Select(g => g.GetString()!).ToArray();
            var unresolved = evidence.Concat(ids.Select(g => graphs.GetValueOrDefault(g, "graph:" + g)))
                .Where(path => !files.ContainsKey("evidence/" + path)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            return new Relationship(r.GetProperty("id").GetString()!, r.GetProperty("kind").GetString()!,
                r.GetProperty("contract").GetString()!, r.GetProperty("status").GetString()!,
                r.TryGetProperty("parent", out var parent) ? parent.GetString() : null, ids, evidence, unresolved);
        }).OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
    }

    internal static string MediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".json" => "application/json",
        ".md" or ".cs" or ".csproj" or ".txt" or ".lean" or ".props" or ".slnx" or ".js" or ".html" or ".css"
            => "text/plain",
        _ when Path.GetFileName(path) is "LICENSE" or "lean-toolchain" or ".gitattributes" => "text/plain",
        _ => "application/octet-stream"
    };

    private static string Role(string path) => path.Contains("/evidence-", StringComparison.Ordinal)
        || path.Contains("/baseline-", StringComparison.Ordinal) || path.EndsWith("/result.json", StringComparison.Ordinal)
        ? "retained-evidence"
        : Path.GetExtension(path) is ".cs" or ".csproj" or ".lean" or ".props" ? "source" : "record";
}
