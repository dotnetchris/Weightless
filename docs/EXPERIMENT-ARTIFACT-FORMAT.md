# Weightless portable artifact format 1

`weightless.experiment` version 1 uses UTF-8 HTML without BOM, with LF line endings. The installed reader expects the canonical Weightless presentation and two adjacent inert elements immediately after its fixed header. A third inert element holds the reading plan and provenance. No scripts execute during CLI inspection or recovery.

```html
<script id="weightless-envelope" type="application/json">{"format":"weightless.experiment","payloadBytes":1234,"payloadEncoding":"base64","payloadMediaType":"application/zip","payloadSha256":"...","version":1}</script>
<script id="weightless-payload" type="application/octet-stream">...</script>
```

The verifier checks exact framing and compares the document with the trusted renderer's reproduction. An additional inert copy template lets the reader download the exact HTML offline by filling the ZIP and copy slots from the document. Preserve this reader and renderer together when introducing a new grammar or renderer revision. [Independent recovery](EXPERIMENT-PUBLICATION.md#independent-recovery) needs the envelope and payload, an ordinary ZIP reader and a SHA-256 implementation.

The ZIP uses stored entries and UTF-8 names. `manifest.json` comes first. Remaining entries are ordinal by archive path and use `evidence/<original-path>`. The profile fixes ZIP versions to 2.0 with creator system zero, UTF-8 flag bit 11, zero attributes and the DOS timestamp 1980-01-01 00:00:00. CRCs and lengths are present in local and central records. Canonical archives have no encryption, extra fields, descriptors, comments, links or trailing bytes. Empty directories are declared by original path and materialized by the extractor. ACLs, executable bits, alternate streams and filesystem timestamps are outside the profile.

The manifest contains `schema` (`weightless.experiment/1`), `snapshot` and `snapshotId`. The snapshot declares identity, capture revision, roots, explicitly published outputs, empty directories, omissions, dependencies, reproduction steps, semantic-cube relationships, optional predecessor digest and every original entry. Each file record names archive and original paths, role, kind, byte length, MIME type, SHA-256 and Git revision where available. Raw run provenance is stored verbatim.

Format JSON uses recursively ordinal properties, compact UTF-8, the .NET 10 default System.Text.Json encoder, uppercase hexadecimal digests and signed 64-bit integer counts. Arrays preserve sequence. The capture adapter sorts inventories, declared roots, omissions, dependencies and relationships. Snapshot identity hashes the canonical snapshot alone. Payload identity hashes the exact ZIP. Publication identity hashes final HTML and is recorded externally. Re-rendering preserves ZIP and snapshot identities.

| Bound | Limit |
| --- | ---: |
| HTML | 64 MiB |
| ZIP | 40 MiB |
| Original file | 16 MiB |
| Manifest | 4 MiB |
| Paths including manifest and empty directories | 4,096 |
| Archive path | 512 UTF-8 bytes |
| Plan input and canonical encoded plan | 256 KiB each |

Capture enumerates the full Git revision with replacement objects disabled. Explicit published outputs are checked for reparse points and captured twice with matching inventories and bytes. Use a completed LabRun directory or a sealed snapshot with a cooperating writer. The extraction caller controls the output parent for the duration of the operation.

Declared omissions or unresolved semantic-cube references make the snapshot incomplete. Verification recomputes the relationships from the archived cube and inventory. A strict publication rejects incomplete evidence. If canonical JSON escaping expands a plan beyond its budget, the normal policy uses the baseline and strict-plan mode rejects it.

`import-pilot` accepts the single pinned 0016/v1 HTML by its external SHA-256 and verifies its ZIP digest. It creates a public package with the same original evidence file bytes, a new manifest and a link to the legacy ZIP digest. Use the fixed v1 control to recover the original ZIP bytes.

## Presentation decisions

The HTML Anything patterns came from the [donor assessment](../experiments/0016-PortableArtifacts/donor-review.json). The new implementation carries zero donor code, templates, fonts or assets. It uses native tables, overview-to-detail navigation, previews and user-initiated downloads. [Pinned upstream Apache 2.0 license](https://raw.githubusercontent.com/nexu-io/openmotion/975fb3bcb98f1777781fb4c738902d36e32c8c46/LICENSE)

The plan selects chapter order, interpretations and typed readouts. A readout projects columns from an archived JSON array via validated JSON Pointers, including effect traces and metrics as rows. Source inspection and semantic-cube relationships use built-in views. The fallback exposes retained verdicts, controls, counterexamples, relationships and the complete inventory. Invalid or unavailable plans leave an explicit fallback status. Supply model-authored plans as local JSON. Optional synthesis fields carry the provider, model, skill, prompt digest, settings and coverage when known.

The browser and optional Windows viewer share the trusted renderer. The Windows project builds separately from the portable solution. Measure HTML and ZIP sizes independently of the experiment's stored program images, vocabulary and decoders.
