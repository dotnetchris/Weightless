namespace Weightless.Artifacts;

internal static class SafeFiles
{
    internal static void CheckAncestors(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is not null) CheckAncestors(parent);
        try
        {
            Format.Require(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint),
                "Reparse points are outside the capture and extraction profile.", ArtifactError.Policy);
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    internal static void WriteNew(string path, ReadOnlySpan<byte> bytes, Action<string> verify, CancellationToken token)
    {
        var target = Path.GetFullPath(path);
        CheckAncestors(target);
        var parent = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, ".weightless-" + Guid.NewGuid().ToString("N") + ".tmp");
        using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            try { stream.Write(bytes); stream.Flush(true); }
            catch
            {
                stream.Dispose();
                File.Delete(stage);
                throw;
            }
        }
        try
        {
            verify(stage);
            token.ThrowIfCancellationRequested();
            CheckAncestors(target);
            File.Move(stage, target);
        }
        finally { File.Delete(stage); }
    }

    internal static void ExtractNew(string path, IEnumerable<KeyValuePair<string, byte[]>> files,
        IEnumerable<string> emptyDirectories, CancellationToken token)
    {
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var parent = Path.GetDirectoryName(target) ?? throw new IOException("Choose a new recovery directory.");
        CheckAncestors(target);
        if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Recovery destination already exists.");
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, ".weightless-" + Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(stage);
        else Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            foreach (var directory in emptyDirectories)
            {
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Within(stage, directory));
            }
            foreach (var (relative, bytes) in files)
            {
                token.ThrowIfCancellationRequested();
                var file = Within(stage, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(bytes);
            }
            token.ThrowIfCancellationRequested();
            CheckAncestors(target);
            Directory.Move(stage, target);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
    }

    private static string Within(string stage, string relative)
    {
        var file = Path.GetFullPath(Path.Combine(stage, relative));
        Format.Require(file.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.Ordinal), "Recovery path escaped staging.");
        CheckAncestors(file);
        return file;
    }
}
