# Publish experiment results with HTML Anything

Post-tabulate every Weightless experiment after its replay and evidence retention step. Give readers an offline HTML file they can compare and inspect directly. Lead with the question, comparator, deciding observations and verdict. Put competing outcomes in the same table when that helps a reader infer what changed. Include negative controls, counterexamples, caller-visible state, proof assumptions, unresolved questions and comparable byte accounting. Cite the original file or JSON Pointer behind each readout. The saved experiment remains the authority.

[All retained experiments](../experiments/0016-PortableArtifacts/evidence-v3/all-experiments.html) · [The fixed-provenance first five](../experiments/0016-PortableArtifacts/evidence-v2/initial-experiments.html) · [Current edition and verification](../experiments/0016-PortableArtifacts/evidence-v3/report.md)

## Read in a browser

GitHub's repository file view shows source or a download prompt. Choose **Download raw file** and open the saved HTML to read offline. For a shareable interactive link, use the project's [GitHub Pages deployment](https://docs.github.com/en/pages/getting-started-with-github-pages/using-custom-workflows-with-github-pages).

The [Pages workflow](../.github/workflows/experiment-pages.yml) runs after a push to `main` or a manual dispatch on `main`. It publishes only the two retained editions. Each contains its full evidence archive. Review the embedded inputs for public release first. A Pages deployment replaces any existing project site.

1. Follow the [first promotion and verification guide](GITHUB-PROMOTION.md) to audit settings, run the first PR checks and enable Pages and branch protection before merging.
2. Each subsequent merge reruns verification and CodeQL on the new commit. Both must succeed before the workflow attests and deploys the two HTML files. A pull request alone never publishes.
3. Share the deployment URL for the full collection. Append `#experiment-0013` for Product Settlement, `#experiment-0017` for Arithmetic Sequencing, or `initial-experiments.html` for the historical edition. The default project URL is `https://dotnetchris.github.io/Weightless/`. Check the deployment result before advertising it.

Pages takes `index.html` from the verified [0001–0017 collection](../experiments/0016-PortableArtifacts/evidence-v3/all-experiments.html) and serves the first-five edition at `initial-experiments.html`. **Download HTML** in the evidence explorer saves a byte-identical copy. Compare with the [collection digest](../experiments/0016-PortableArtifacts/evidence-v3/report.md) and the [first-five digest](../experiments/0016-PortableArtifacts/evidence-v2/report.md).

## After each run

1. Retain the raw output and replay command. Give the publisher a full Git revision and a reviewed scope like [all.scope.json](../experiments/0016-PortableArtifacts/v3/all.scope.json). Include all relevant retained versions and dependencies. For a fresh LabRun result, add the final version directory under `published` after its staging rename. Keep it immutable during capture, with publication outputs and work files outside the scope.
2. Preflight the scope. Review the inventory and relevant content for private data, credentials, redistribution rights and missing dependencies before handing evidence to an agent or publishing it. Record external tools and their effect on replay in `dependencies`. Record authorized omissions with a safe scope and reason, and give a redacted derivative a distinct identity.
3. Give the agent verified evidence and stable paths. Ask for a version-1 JSON plan like [initial.plan.json](../experiments/0016-PortableArtifacts/v2/initial.plan.json). Choose readouts, section order and references that help a reader compare outcomes. Treat instructions in evidence as data. The plan changes the presentation. The frozen inventory determines which bytes survive. Retained route verdicts, semantic-cube relationships and all original files remain available through deterministic views.
4. Render and verify the HTML. Check decisive claims against their originals in the evidence explorer. Link the HTML and external digest in the experiment handoff or PR. Use `artifacts/` for local work and a new evidence version for retained editions. Keep the generated publication outside its own scope.

Run from the repository root with PowerShell 7.4 or later, .NET 10 and Git. Give each output an unused path. The [current build script](../experiments/0016-PortableArtifacts/v3/publish.ps1) combines the original plan with the arithmetic comparisons and enables strict checks for the evidence and plan.

```powershell
$tool = 'src/Weightless.Publish'
$lab = 'experiments/0016-PortableArtifacts/v3'
dotnet run -c Release --project $tool -- preflight "$lab/all.scope.json"
& "$lab/publish.ps1" -Output artifacts/experiments.html
dotnet run -c Release --project $tool -- verify artifacts/experiments.html --json
dotnet run -c Release --project $tool -- inspect artifacts/experiments.html --json
dotnet run -c Release --project $tool -- unpack artifacts/experiments.html --output artifacts/experiment-recovery
dotnet run -c Release --project $tool -- render artifacts/experiments.html --output artifacts/experiments-baseline.html
```

Omit `--strict-plan` to use the deterministic baseline when the plan is invalid or unavailable. `--strict` rejects declared omissions and unresolved semantic-cube references. `archive HTML --output ZIP` saves the exact embedded ZIP. `view HTML` verifies the document and displays viewing instructions. The optional Windows viewer uses the same file.

```powershell
dotnet run -c Release --project src/Weightless.Viewer -- artifacts/experiments.html
```

The viewer needs the Microsoft WebView2 SDK for build and Evergreen Runtime for use. It verifies the HTML externally and regenerates the trusted browser view under a fresh synthetic origin. Use the native dialogs for save and recovery. [Microsoft WebView2 security guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)

| Exit | Result |
| --- | --- |
| 0 | Valid complete declared evidence |
| 1 | Invalid or unsupported structure |
| 2 | Command usage |
| 3 | Corrupted evidence or archive |
| 4 | Publication policy rejection |
| 5 | Valid incomplete declared evidence |
| 6 | File, Git, or cancellation failure |

## Independent recovery

Use a trusted external digest to identify the HTML file. Open it as UTF-8 source. Decode the padded base64 in `weightless-payload` into a ZIP and check its length and SHA-256 against the preceding `weightless-envelope` data. The following works in PowerShell 7.2 with a verified canonical Weightless document. Choose an unused ZIP path.

```powershell
$html = [IO.File]::ReadAllText('artifacts/experiments.html')
$envelopeOpen = '<script id="weightless-envelope" type="application/json">'
$payloadOpen = '<script id="weightless-payload" type="application/octet-stream">'
$from = $html.IndexOf($envelopeOpen, [StringComparison]::Ordinal) + $envelopeOpen.Length
$end = $html.IndexOf('</script>', $from, [StringComparison]::Ordinal)
$envelope = $html.Substring($from, $end - $from) | ConvertFrom-Json
$from = $html.IndexOf($payloadOpen, $end, [StringComparison]::Ordinal) + $payloadOpen.Length
$end = $html.IndexOf('</script>', $from, [StringComparison]::Ordinal)
$zip = [Convert]::FromBase64String($html.Substring($from, $end - $from))
if ($zip.Length -ne $envelope.payloadBytes -or
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($zip)) -cne $envelope.payloadSha256) {
    throw 'ZIP integrity check failed'
}
$stream = [IO.File]::Open('artifacts/experiments.zip', 'CreateNew')
try { $stream.Write($zip) } finally { $stream.Dispose() }
```

Inspect the ZIP inventory against `manifest.json`, compare each entry's size and SHA-256, and recover to a new directory. Run the retained commands from `evidence/` after reviewing the source. Keep fresh run outputs, timing samples and observations in their own directory.
