namespace Weightless.Artifacts;

public sealed record Dependency(string Name, string? Version, string? Sha256, string Retrieval, string Effect);
public sealed record Omission(string Scope, string Reason);
public sealed record Relationship(string Id, string Kind, string Contract, string Status,
    string? Parent, string[] Graphs, string[] Evidence, string[] Unresolved);
public sealed record Entry(string ArchivePath, string OriginalPath, string Kind, string Role, int Bytes,
    string Sha256, string MediaType, string? Revision);
public sealed record Snapshot(string Id, string? Revision, string[] Roots, string[] Published, string[] EmptyDirectories,
    Dependency[] Dependencies, Omission[] Omissions, string[] Reproduction, Relationship[] Relationships,
    string? PreviousPayloadSha256, Entry[] Entries)
{
    public bool Complete => Omissions.Length == 0 && Relationships.All(r => r.Unresolved.Length == 0);
}

public sealed record Manifest(string Schema, string SnapshotId, Snapshot Snapshot);

public sealed record Scope(int Version, string Id, string Revision, string[] Roots,
    string[]? Published = null, Dependency[]? Dependencies = null, Omission[]? Omissions = null,
    string[]? Reproduction = null, string? PreviousPayloadSha256 = null);
