# Verification of the 0001–0017 edition

The [offline collection](all-experiments.html) is the source for the GitHub Pages `index.html`. Its [Arithmetic Sequencing chapter](all-experiments.html#experiment-0017) includes five retained versions, with side-by-side C# and decoded outcomes, fault and guard observations, and complete image and decoder costs. The [first-five edition](../evidence-v2/initial-experiments.html) retains its own deployment path and [digest](../evidence-v2/report.md).

| Identity | Value |
| --- | --- |
| HTML bytes | 5,353,268 |
| HTML SHA-256 | `B2BCB1EC526B91E5FF209D045DE4AC5653A21E4509DE81ADFF0B2435F3B24124` |
| Embedded ZIP bytes | 3,470,412 |
| Embedded ZIP SHA-256 | `63A953146DE6E676AD30F8CE2EAFABE6F69D636B0AD7CB2AB09475EB8C67B613` |
| Snapshot ID | `D6EC2D6838BA93B073825A67C37D33635ABA2FD60D96151EAA8B6D3DA07271E1` |
| Reading plan SHA-256 | `C980F091C340388EEAEC18BA6B7B935F9473CE81985B2A9CA4DBE7F340C8DE58` |

The [reviewed scope](../v3/all.scope.json) takes 254 Git blobs from the pinned 0001–0016 revision and adds 147 explicitly selected files from 0017, including lab source, the handoff and the retained outputs. It links to the previous collection by its ZIP digest. The publication contains 401 original files and resolves all declared evidence relationships. [Lab contracts and replay commands](../../0017-ArithmeticSequencing/README.md)

## Local verification

On 2026-12-17, .NET SDK 10.0.401 on Windows rebuilt the collection byte for byte. The [portable verification script](../../../.github/verify.ps1) passed all 21 lab routes, the 14 milestone cases and the 304 publisher checks. All five arithmetic routes ran again from the unpacked source and reproduced all 127 retained evidence files byte for byte.

Chromium 153 and Firefox 155 passed the [browser checks](../v2/browser-check.cjs) offline and over loopback. They verified the downloads, the 17 chapters, the inventory collision, the ordered and grouped controls, the four changed fault operations and the 23-byte selection. The Windows pilot and the WebView2 isolation probe passed with the retained editions. The [Pages verification workflow](../../../.github/workflows/verify.yml) runs these checks before deployment.

## Rebuild and recover

Run from the repository root with the pinned Git history, PowerShell 7.4 or later and the .NET 10 SDK. Choose unused output paths.

```powershell
$lab = 'experiments/0016-PortableArtifacts'
$publisher = 'src/Weightless.Publish'
dotnet run -c Release --project $publisher -- preflight "$lab/v3/all.scope.json"
& "$lab/v3/publish.ps1" -Output artifacts/pages-index.html
dotnet run -c Release --project $publisher -- verify artifacts/pages-index.html --json
dotnet run -c Release --project $publisher -- unpack artifacts/pages-index.html --output artifacts/pages-recovery
```

The [Pages workflow](../../../.github/workflows/experiment-pages.yml) stages and attests the retained files after verification and CodeQL succeed on upstream `main`. [Verify the deployed bytes and attestation](../../../docs/GITHUB-PROMOTION.md#5-verify-what-readers-receive).
