# Portable experiment artifacts · Implementation handoff

**Implementation.** The public publisher and all-experiments collection live in [0016/v2](../experiments/0016-PortableArtifacts/README.md#publications). Use the [operator workflow](EXPERIMENT-PUBLICATION.md) and the [public format](EXPERIMENT-ARTIFACT-FORMAT.md) for current commands and decisions. The requirements below describe the settled handoff that v2 tests.

**Decision for v1.** Publish a frozen Weightless experiment as one offline HTML file. A .NET library owns capture, verification, recovery and assembly. A separate, replaceable presentation plan explains the results. Browser JavaScript supplies interaction. A Windows viewer consumes the same file. Keep the evidence authoritative even when the presentation is wrong, incomplete or unavailable.

**Start here.** Run the [0016 pilot check](../experiments/0016-PortableArtifacts/README.md#reproduce-the-publication), open the [initial series](../experiments/0016-PortableArtifacts/evidence-v1/initial.html) offline and inspect the two failed transfers. The first implementation PR should introduce the package library, strict reader and recovery tests in **0016/v2**, retaining v1 as the control. Make a branch from the reviewed handoff, follow [CONTRIBUTING](../CONTRIBUTING.md) and preserve earlier versions. Do not copy a private brief or machine paths into the repository.

The pilot settles the corpus, expected user experience and historical identities. Its fixed reader compares an entire publication against a local rebuild. Its script reads a known stored ZIP. **Neither is a general parser for untrusted files.** The public format below has a distinct identifier. Support the pilot as a pinned import fixture, without weakening the public parser. Keep the pilot ZIP intact when changing its presentation. Converting to the public schema is an explicit new package with a link to the pilot digest.

## 1 · What owns the evidence

| Existing authority | Required integration |
| --- | --- |
| Experiment README, seeds, versioned source and retained files | Capture their original paths and bytes. Early labs have no uniform result envelope. Treat missing fields as unknown. |
| [Semantic cube](../experiments/semantic-cube-v1.json) | Resolve graph artifacts and relationship evidence relative to `experiments/`. Keep relationship IDs, parents, observation contracts and statuses. Record unresolved edges. Never infer proof from a passing replay. |
| [Core suite](../src/Weightless/ExperimentSuite.cs), [bindings](../src/Weightless/CSharpSeeds.cs), [timing metadata](../src/Weightless/Benchmark.cs) | Preserve Roslyn versus hand-built provenance, both wire files, all observations, malformed inputs, original samples and runtime identity. Fresh process IDs and timings belong to a separate run. |
| [LabRun](../experiments/0006-Settlement/support-v1/LabRun.cs) and [route imports](../experiments/0006-Settlement/support-v1/LabRoute.props) | Consume published directories after the staging rename. Include pinned parent seed, shared source, route, version, verdict and checks. A successful harness can establish a refutation. Never scan staging or assume all labs use this envelope. |
| [Product settlement](../experiments/0013-ProductSettlement/evidence-v1/result.json) | Second integration case. Close over the three saved programs, source dependencies and controls. When both versions return 11, show both different caller histories. |
| [Graph specification](GRAPH-FORMAT-V1.md) and [milestone](../GOALS.md) | Preserve program framing, bindings, shared vocabulary and decoder charges. Report ZIP/HTML sizes separately. Publication size has no bearing on the tenfold goal. |

There is no repository experiment database, model scheduler, ASP.NET service, test framework or desktop host to extend. Use `net10.0`, nullable, warnings as errors and repository-style executable checks. Reuse System.Text.Json, System.IO.Compression and SHA256. Introduce a dependency only for a demonstrated gap. Keep publishing out of the measured host and its source fingerprint.

- Put the reusable, headless library in `src/Weightless.Artifacts`. Use a thin sibling console project `src/Weightless.Publish` with the argument and exit conventions of [Program.cs](../src/Weightless/Program.cs). Add cross-platform projects to the solution. Keep new experiment checks under `experiments/0016-PortableArtifacts/v2`, with results in `evidence-v2` and temporary outputs below `artifacts/`.
- Keep the Windows-specific project separate. Use a single set of trusted CSS, JS and semantic HTML components embedded as .NET resources. Generate the static reading experience in C#. Use browser code for interaction, search, viewing individual files and download. No Node build, server, account or agent is needed to read an artifact.
- Begin with an offline plan file as the agent boundary. An agent can inspect verified inputs and return JSON. No backend or new service is required. Run a real synthesis smoke test before declaring agent support complete.

## 2 · Subsuming HTML Anything

Reviewed [OpenMotion legacy at 975fb3b](https://github.com/nexu-io/openmotion/tree/975fb3bcb98f1777781fb4c738902d36e32c8c46), including its [root license](https://github.com/nexu-io/openmotion/blob/975fb3bcb98f1777781fb4c738902d36e32c8c46/LICENSE). The [component inventory](../experiments/0016-PortableArtifacts/donor-review.json) identifies seven reviewed files. The pilot independently implements the useful behaviors. **No donor files, generated assets, fonts, libraries or templates were incorporated.**

Keep content-led selection of section count and arrangement, experimental readouts, overview-to-detail navigation, preview and downloadable originals. Replace the prompt's CDN assumptions with bundled resources. A reverse conversion to Markdown cannot recover a binary or a discarded contradiction. Discard the chat, account, video, social export, Electron, Next.js and orchestration stacks. An iframe granting scripts and same-origin access is unsuitable for the native trust boundary.

For future imports, expand the inventory with original path and commit, destination, copyright, SPDX identifier, changes and notices for each component. Review nested assets separately. Block unresolved rights. Carry required licenses, modification notices and applicable NOTICE content in every distribution that includes the material, including emitted HTML. Check the actual output in CI.

## 3 · Capture and identity contract

1. **Choose a checkpoint.** A reviewed declaration supplies series/route ID, version, repository revision, roots, related inputs, published outputs, policies and dependencies. For fixed history resolve a full commit, disable Git replacement objects, enumerate trees and read blobs without checkout conversion. Fail on missing objects, symlinks or submodules. Never default to HEAD. Archive the recorded dirty flag and base of the original run separately from the capture revision.
2. **For live work**, explicitly opt into a staged snapshot. Include changed, untracked and ignored evidence under declared roots. Use an immutable checkpoint or writer lock with before/after path and digest checks. Reject changes or retry the entire capture. Reject junctions and reparse points at every level. Keep outputs, caches and staging outside inputs. No recursive repository sweep. Preserve binary, empty and Unicode files. Declare empty directories explicitly. Reject required unsupported metadata such as ACLs or alternate streams. Future non-file records need a versioned materializer and original IDs.
3. **Preflight before release or model access.** Review the deterministic inventory for secrets, private data, restricted assets, absent dependencies and limits. Stop on unresolved conflicts. Only authorized exclusions may produce a redacted derivative with a new ID, reason and safe scope description. Never include excluded bytes or sensitive diagnostics. Strict mode rejects required omissions. Distinguish complete declared evidence, offline viewing and independent reproduction. List external SDKs, tools, services or licensed data with version, digest where known, reason, retrieval and effect on replay.
4. **Freeze before interpretation.** Hand the agent read-only evidence and stable references. Accept a separate plan with no inventory operations. Build the ZIP from the frozen files alone. Stage the final publication beside its destination, verify, then rename without overwriting. On failure or cancellation discard only owned temporary files.

### Public wire profile to implement

One UTF-8 HTML document without BOM, LF line endings. Reserve exactly these adjacent inert elements, with one LF between them. The strings below illustrate the grammar.

```html
<script id="weightless-envelope" type="application/json">{"format":"weightless.experiment","version":1,"payloadEncoding":"base64","payloadMediaType":"application/zip","payloadSha256":"…","payloadBytes":1234}</script>
<script id="weightless-payload" type="application/octet-stream">…</script>
```

Use a bounded non-executing reader. Require unique IDs, types and canonical framing. Reject ambiguous markup, duplicate attributes or properties, extra containers, malformed UTF-8, unknown versions, noncanonical base64, whitespace inside base64 and mismatched lengths. Specify an exact trusted document grammar with fixed delimiters and safely encoded variable slots, or use an inert standards parser and validate placement. Reject lookalikes in comments or strings. Never use regex to scrape arbitrary HTML. Escape less-than signs in embedded JSON. Hash the decoded ZIP before parsing it.

- ZIP32, stored entries, UTF-8 names with forward slashes, manifest first, then ordinal path order. Pin timestamp to DOS 1980-01-01 00:00:00, attributes zero, no encryption, descriptors, comments, extras or trailing bytes. Pin creator/version bytes in golden tests. Bound v1 to 64 MiB HTML, 40 MiB archive, 16 MiB per file, 4 MiB manifest, 4,096 entries and 512 UTF-8 bytes per path. These are initial engineering limits to measure at the boundary. Fail explicitly above them.
- `manifest.json` contains schema, snapshotId and snapshot. Store original paths under `evidence/<repo-path>`, materialized state under `records/` and additional licenses under `licenses/`. The snapshot contains identity, revision and run provenance, scope, exclusions, completeness, dependencies, reproduction commands, relationships and all entries except the manifest. Each entry gives archive path, original identity, kind, role, length, SHA-256, media type and available source links. Keep original records verbatim. References use the original path plus a JSON Pointer, line range or record ID, bound to its digest.
- Canonical JSON uses compact UTF-8, ordinal property order recursively, integer counts, uppercase hex digests, JSON booleans and explicit null for unknown fields. Use the default System.Text.Json encoder pinned by test vectors. Sort unordered lists by stable ID and retain semantic sequence for effects, steps and cases. Snapshot ID is SHA-256 of the canonical snapshot object alone. Payload digest covers exact ZIP bytes including manifest. Publication digest covers final HTML externally. Put renderer, plan, model and prompt metadata outside the archive. Never hash a structure containing its own digest.
- Verify local and central headers, offsets, non-overlap, lengths, CRCs, entry type, canonical names, exact inventory, every byte digest and recomputed snapshot ID. Reject roots, drives, backslashes, colons, dot segments, controls, trailing spaces/dots, Windows device names, duplicate names, file/directory conflicts, non-NFC paths and case or normalization collisions. Never normalize two originals into one. Enforce limits both before allocation and during reads. No link traversal or ZIP expansion tricks. Verify completely before extraction. Use a private fresh sibling directory, enforce containment and exclusive creation without following links, then rename into an absent target. Never run extracted code.
- Recovery without Weightless follows the [pilot example](../experiments/0016-PortableArtifacts/README.md#recover-without-javascript-or-the-publisher). For public artifacts read the two reserved elements as data, decode standard padded base64, compare byte count and SHA-256, inspect the ZIP and manifest with ordinary tools and verify all entries. Use an independent trusted digest for authenticity checks. Anyone able to replace a document can replace its embedded hashes.

## 4 · Rich content and fallback

Author against the immutable snapshot. Allow the plan to select a question, a sequence of narrative, comparison, timeline, effect trace, code, plot and relationship components, and a constrained layout. Keep the explorer outside that sequence. The following illustrates a claim binding. Resolve its path inside the snapshot before accepting it.

```json
{
  "version": 1,
  "sections": [{
    "kind": "comparison",
    "label": "Recorded observation",
    "title": "A valid sum can fail during transfer",
    "evidence": [{
      "path": "experiments/0001-Addition/checked-transfer-v1.json",
      "pointer": "/observations/1/checkedI32"
    }]
  }]
}
```

Resolve references to digests during compilation. Check schema, bounds, source types, value units, row counts and references. Obtain plotted values and verdicts from evidence. Label interpretations and hypotheses. Always expose refutations, failures and unresolved claims in a deterministic index even when an agent omits them. Preserve the distinction between a model proof and implementation tests. Treat instructions found inside evidence as inert data. Forbid raw agent markup, scripts, SVG, URLs and arbitrary CSS. Escape text, use DOM text nodes and trusted drawing components. Record provider, model, tool/skill version, prompt digest, settings, coverage, plan hash and outcome when known. Never invent absent metadata.

On no model, timeout, invalid plan or unresolved reference, emit the complete baseline and a safe diagnostic. A requested strict-plan mode may fail before writing. Re-render from a verified artifact with its **identical ZIP bytes**, even when the original checkout no longer exists. Require a second layout that begins with the guarded theorem and walks backwards to the witnesses.

Every view includes searchable paths, source/hex inspection, all entries and metadata, reproducible commands, license notices, exact single-file and archive downloads, keyboard navigation, accessible tables and script-free recovery text. Load content on demand. Use an early restrictive CSP, trusted script hashes, no eval, remote fonts, requests, frames, forms, service workers or adjacent fetches. Test double-click with networking disabled. Self-reported verification inside the document cannot establish trust.

## 5 · Operator interface and optional Windows host

Commands for the sibling executable, shown after `dotnet run -c Release --project src/Weightless.Publish --`. See the [operator workflow](EXPERIMENT-PUBLICATION.md) for scope and plan options, independent recovery and the optional Windows viewer.

```text
pack scope.json --output series.html [--plan reading.json] [--strict]
verify series.html --json
inspect series.html --json
unpack series.html --output recovered
render series.html --plan alternate.json --output alternate.html
view series.html
```

Use exit 0 for valid complete evidence, 1 for invalid structure, 2 for usage, 3 for corruption, 4 for policy rejection, 5 for valid incomplete evidence and 6 for operational failure. Return machine-readable status, IDs, omissions and diagnostics without secrets. Never execute HTML for inspect, verify, render or unpack. Never promote an imported claim to settled knowledge automatically.

Deliver an optional `net10.0-windows` WPF viewer using Evergreen WebView2. Use the headless verifier before navigation. Rebuild the view from verified evidence and validated data using the installed renderer. Never navigate to supplied active markup. Put identity, completeness, file open/drop, save and extraction in native UI. Provide zoom, navigation and copy. Detect missing runtime and give browser/CLI instructions without installing anything.

Serve only the regenerated document under a unique virtual HTTPS host mapped to an isolated staging directory with cross-origin access denied. Use a fresh disposable profile. Apply policy before navigation. Allow only the exact document URL and local fragments. Deny network and worker requests, frames, popups, permissions, browser downloads, external launches, web messaging and host objects. No HTTP listener or generic bridge. Native operations require user-selected destinations. Clear mappings, profile and stage on close. Validate with the actual Windows host, including a second artifact attempting to read prior state.

## 6 · Delivery gates

| Increment | Evidence required before advancing |
| --- | --- |
| M0 · Control | Reproduce 0016/v1. Confirm 50 blobs, 17 source inputs, five seed hashes and five cube relationships. Keep the [donor ledger](../experiments/0016-PortableArtifacts/donor-review.json) current. |
| M1 · Headless core | Golden format vectors, independent recovery, two roots and shuffled enumeration yield identical bytes on the declared toolchain. One-byte input change changes snapshot ID. A live mutation aborts. Test empty/Unicode/binary trees, omissions, duplicate fields, malformed containers, forged hashes, undeclared entries, unsafe paths, links, bombs, cancellation and occupied targets. Leave destinations untouched on failure. |
| M2 · Browser | Playwright Chromium and Firefox over file and loopback HTTP. Assert zero external requests, keyboard and narrow layout, static fallback, exact downloads, inert malicious text/closing tags/SVG. Measure startup, peak memory, search and extraction on the pilot and maximum supported payload. |
| M3 · Synthesis | Two materially different plans, a hostile exclusion request, an invalid reference, timeout and an unavailable model. Test offline with fixtures and record one real model run separately. Compare exact ZIPs across all successful publications. |
| M4 · Windows | Native open, verification, extraction, missing runtime, forged status, disallowed navigation, permissions, bridge attempts and origin isolation. Record unavailable coverage explicitly. Browser tests cannot close this gate. |
| M5 · Settlement | Republish **all five initial experiments** as one navigable collection with stable chapter links and independent evidence access. Run the table below on the actual generated file, extract, replay and re-render. Repeat on 0013 and rerun the current suite. Retain commands, input and output hashes, environment, results, negative controls and limitations in the new version. |

### Fixed-provenance acceptance matrix

| Chapter | Required observation in the rich view | Deciding check |
| --- | --- | --- |
| 0001 Addition | Both intermediate overflow witnesses, all four wrapping comparisons and eight successful baseline observations | Toggling policy changes two disagreements to zero. A passing codec cannot erase a refuted rewrite. |
| 0002 Hello World | Roslyn-bound call, one stdout write, escaped Windows CRLF, 31 bytes for both codecs | A fresh LF platform result must remain a separate observation. |
| 0003 Buffer | Hand-built graph compared with C#, both codecs and six cases | The same bounds exception leaves [10, 99, 30] after a store or [10, 20, 30] on a failed store. |
| 0004 Typed Context | All 12 files, 62 observations, 16 rejected inputs, sizes, timings and provenance | 334 → 270 bytes on the chain. At 19 bytes plain baseline and constrained packed differ on (−1, 0). Preserve raw measurements and the original dirty base. |
| 0005 Guarded Addition | Both parent failures fall back. Show six probes, 1,331 grid cases, 773 admitted and 110 final overflows | Keep C# tested separately from Lean proved under the value-or-overflow observation. Include theorem, toolchain and checker output. |

A fresh run may compare parsed verification records ignoring **only** the process ID on the same platform. Never remove that ID from the archive. Compare all 12 wire images byte for byte. Never replace old timings with new numbers. The release fails if the reader can recover only the narrative, if a new host silently replaces the measured source, or if a different plan changes any archived byte.
