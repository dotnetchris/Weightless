# Verification of the 0001–0017 edition

The [offline collection](all-experiments.html) is the source for the GitHub Pages `index.html`. Its [Arithmetic Sequencing chapter](all-experiments.html#experiment-0017) includes four retained versions, with side-by-side C# and decoded outcomes, fault and guard observations, and complete image and decoder costs. The [first-five edition](../evidence-v2/initial-experiments.html) retains its own deployment path and [digest](../evidence-v2/report.md).

| Identity | Value |
| --- | --- |
| HTML bytes | 4,999,559 |
| HTML SHA-256 | `93D674BB0E9205C0755DAEFEFE73B04250880CF0F8F4BBF2EC2D5F95F762E1EF` |
| Embedded ZIP bytes | 3,227,133 |
| Embedded ZIP SHA-256 | `64CD49F302168E895AFFDE520343EB7189E312D6C7E782060ED425BF46DAA28E` |
| Snapshot ID | `5697828ECF9F1C5B1F6999978FBD0816BCA893936426F89B92431485461B96DB` |
| Reading plan SHA-256 | `17243FF5A040D029BA1F94CACAE915D735F2CC4FAC70D523F1D7D29C5642B3AB` |

The [reviewed scope](../v3/all.scope.json) takes 254 Git blobs from the pinned 0001–0016 revision and adds 139 explicitly selected files from 0017, including lab source, the handoff and the retained outputs. It links to the previous collection by its ZIP digest. The publication contains 393 original files and resolves all declared evidence relationships. [Lab contracts and replay commands](../../0017-ArithmeticSequencing/README.md)

## Local verification

On 2026-12-16, .NET SDK 10.0.401 on Windows rebuilt the collection byte for byte. The [portable verification script](../../../.github/verify.ps1) passed all 20 lab routes, the milestone cases and the 304 publisher checks. The solution build used one MSBuild node in the local environment.

The unpacked archive recovered all 121 retained 0017 replay files byte for byte. All four routes replayed from the recovered source and reproduced those files. A static HTML check confirmed the 17 chapters and the decisive arithmetic readouts and evidence references. The existing Windows WebView2 viewer binary passed its two-edition isolation probe with the first-five edition and the new collection. Local dependency downloads and the offline browser preview were unavailable. The Chromium and Firefox interaction checks are part of the [Pages verification workflow](../../../.github/workflows/verify.yml).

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
