# 0016 · Portable experiment artifacts

**Question.** Can one offline document explain a failed rewrite, its repair and three related experiments while preserving the original programs, observations and proof record? A missing witness, a changed byte or attribution to the wrong source defeats the claim.

**Tested on the initial series.** Download [What survives a rewrite?](evidence-v1/initial.html) and open the saved HTML in a browser. Switch overflow policies, compare the two buffer faults, inspect the byte savings and follow the original failures into the guarded probes. The evidence browser includes the source, raw timings, rejected wires, checker output, license and a ZIP download. [Implementation handoff and next gates](../../docs/EXPERIMENT-ARTIFACT-HANDOFF.md)

## Publications

- [All experiments 0001–0017](evidence-v3/all-experiments.html) adds the four Arithmetic Sequencing versions to the pinned corpus and is the source for the GitHub Pages index. [Rebuild and verification](evidence-v3/report.md)
- [All experiments 0001–0016](evidence-v2/all-experiments.html) covers the retained corpus at `621914a`, including the fixed pilot in chapter 0016. Each chapter links to retained versions, comparisons and evidence.
- [Experiments 0001–0005](evidence-v2/initial-experiments.html) carries the exact 50 Git blobs recovered from the fixed pilot. Use this edition to replay the original benchmark source. The all-experiments collection includes the later host.
- [Verification record](evidence-v2/report.md) · [Publisher and recovery commands](../../docs/EXPERIMENT-PUBLICATION.md) · [Format and implementation decisions](../../docs/EXPERIMENT-ARTIFACT-FORMAT.md)

### Review checks

Keep commit `621914a2b0f8060546b2f2ca3e133debf56214a4` reachable when merging. The full corpus and product scopes need that exact Git tree for a rebuild. Verification, viewing and extraction work without Git history.

The follow-up review passed 304 headless checks and verified both retained HTML hashes from a separate CRLF build. A scope containing only the semantic cube left 14 references unresolved. Strict publication exited 4 without creating a file. A Unicode plan that exceeded the budget after JSON escaping fell back to the baseline while preserving the archive.

Chromium and Firefox opened both local files and the [project Pages paths](../../docs/EXPERIMENT-PUBLICATION.md#read-in-a-browser) on loopback, including the Product Settlement fragment. HTML downloads matched the retained files. The native WebView2 probe passed with both opening orders after correcting profile cleanup. The original v2 publications and measurement record remain unchanged.

## Fixed control

The [first publication](https://github.com/dotnetchris/Weightless/tree/f9a46e728410d55c018e0fdd41c68883685b0de0) contains exactly experiments 0001–0005 and their semantic cube. The pilot archives every blob in that revision's `experiments` and `src/Weightless` trees plus `LICENSE`, `Weightless.slnx`, the graph format and Thanksgiving brief. This is a complete copy of those 50 files. External tools, the rest of the repository, local edits and Git history are outside the boundary. Only the original authors' retained observations are historical results.

The benchmark recorded base `1552d9d541fcd1e0c6c4fec5ce16c44ded17a286` with **dirtyWorktree true**. The 17 inputs identified by its `Benchmark.SourceHash` algorithm at `f9a46e7` reproduce `1CC959C28A65E72C8E3CEF9DBB2CC70C7CF839292D1E025F6BD36827E439434C`. The same paths at handoff parent `67b3d4310f08700116983194b66ad7a368d9e443` yield `6C2B156C1C016024652006C27A475FF9CE37F7042B8744A9D4E2345957E936D7`. Substituting the newer host would break provenance even though it passes the suite. No claim is made about unrecorded machine state.

## Reproduce the publication

Run from the repository root with Git history containing the pinned revision and .NET 10. The golden ZIP and HTML were built on Windows x64 with SDK 10.0.401 and .NET 10.0.12. ZIP header bytes may vary across platforms or runtime versions. The snapshot check uses platform-independent Git bytes.

```powershell
$pilot = 'experiments/0016-PortableArtifacts'
dotnet run -c Release --project "$pilot/v1" -- check "$pilot/evidence-v1/initial.html"
dotnet run -c Release --project "$pilot/v1" -- build artifacts/initial-copy.html
```

Choose a new output path for each build. The checker accepts only the exact regenerated pilot. It compares the full document, decodes the payload and checks archive order, names and every byte against the Git blobs and generated manifest. It never executes the document. The renderer is a reviewed, fixed interpretation of this one snapshot. Changes to evidence or presentation belong in a sibling version.

| Identity | SHA-256 |
| --- | --- |
| Compact snapshot JSON | `29549AF63619F2ADB72B67461D25BEDAB08DE087A9D775E32FF950E393FDD3D1` |
| Stored ZIP · 245,736 bytes | `74DBDACFF2D8F63E81CB2B2E6554503B15FDD630AC6F34E7775BCECAD7701A6A` |
| HTML · 343,550 bytes | `68F7626D01F288094A249537C8E1BC7AA59A70D07F4BE0B9F2E996D7AC46397F` |

### Recover without JavaScript or the publisher

For this exact pilot, use PowerShell 7.2 or later from the repository root. Compare with a trusted copy of the hashes above before opening or extracting. These instructions deliberately reject other publications.

```powershell
$file = 'experiments/0016-PortableArtifacts/evidence-v1/initial.html'
if ((Get-FileHash $file).Hash -ne '68F7626D01F288094A249537C8E1BC7AA59A70D07F4BE0B9F2E996D7AC46397F') { throw 'Unexpected document' }
$html = [IO.File]::ReadAllText($file)
$marker = '<script id="weightless-payload" type="application/octet-stream">'
$start = $html.IndexOf($marker, [StringComparison]::Ordinal) + $marker.Length
$end = $html.IndexOf('</script>', $start, [StringComparison]::Ordinal)
$zip = [Convert]::FromBase64String($html.Substring($start, $end - $start))
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($zip)) -ne '74DBDACFF2D8F63E81CB2B2E6554503B15FDD630AC6F34E7775BCECAD7701A6A') { throw 'Unexpected ZIP' }
[IO.Directory]::CreateDirectory('artifacts') | Out-Null
$stream = [IO.File]::Open('artifacts/initial.zip', 'CreateNew')
try { $stream.Write($zip, 0, $zip.Length) } finally { $stream.Dispose() }
```

Open the ZIP with an ordinary archive reader. Extract to a fresh directory. After reviewing the source, run the archived 0004 README command **from the extracted root**. Keep new output under its own `artifacts/`. The old verifier writes a new verification file in its input directory, so never point it at retained evidence.

## Observations · 2026-12-15

- Two builds matched. All 50 blobs, five seed hashes, 17 benchmark inputs and cube file references checked out. A one-byte edit in the base64 region failed the exact-document check.
- Independently extracted the ZIP and ran the archived Release suite. All 12 wire files matched byte for byte. Verification JSON matched after comparing parsed records without the new verifier process ID. The source fingerprint matched. Timing samples were kept separate. Lean output is archived, with no fresh Lean run.
- Offline Playwright checks passed in Chromium 153 and Firefox 155 on Windows. Checked all 51 entries including the manifest, two checked differences versus zero wrapping differences, the escaped CRLF, both fault histories, six size rows, six probes, five relationships, evidence navigation, path filtering, binary and ZIP downloads, script-disabled recovery text and page width at 390 and 1280 pixels. No external requests observed.
- The current core suite passed separately. Product Settlement reproduced its retained result byte for byte. This publication adds no deployed program encoding and makes no new compaction claim.

The next test is to change the reading order and omit the refutation from a proposed narrative. Every original file and its identity must still survive. The general reader, hostile-input tests, live synthesis, upper-limit measurements and Windows host remain implementation work.
