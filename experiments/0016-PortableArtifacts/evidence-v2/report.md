# Portable artifacts v2 verification

**Tested on 2026-12-15** with .NET SDK 10.0.401 and runtime 10.0.12 on Windows x64. The corpus edition freezes 254 original files across experiments 0001–0016 at revision `621914a2b0f8060546b2f2ca3e133debf56214a4`. The original-corpus edition imports the 50 fixed pilot blobs from revision `f9a46e728410d55c018e0fdd41c68883685b0de0`. Its predecessor ZIP digest is recorded in the snapshot.

| Identity | All experiments | Original five |
| --- | --- | --- |
| HTML bytes | 2,919,177 | 503,653 |
| HTML SHA-256 | `27CCD80E820FFD31B126327A1B0991271719EC9552AABBFFFDACB622640F2E67` | `893F695F12423F2A346281F4595B06E4AA07C1996BE904EA2252549446BCFE23` |
| ZIP bytes | 1,856,509 | 258,527 |
| ZIP SHA-256 | `4735238792822DC691AA27B482FE999A586FB149835251E1C1E8A3CCF5903B81` | `C3C37C3B02F35C2D8ADEAA7ABF38950EC08F2A40BD8160AD3667F6CA7B3B51F9` |
| Snapshot ID | `35FF6B26B8A3D2A28E7EDF89BB0DA1C96909114A77119B8B5E1391390AD8A255` | `830CAA38B7CB81F91DFD8FEE8874878DF542059973E830C5333AE4F2DC7497D3` |

## Observations

- **Headless.** The Release solution built without warnings and the 0016/v2 runner passed **296 checks**. A second Git root and reversed scope order reproduced the same corpus ZIP. A one-byte edit changed staged evidence identity. A ZIP reader independent of the publication code checked each recovered entry. The runner also exercised Unicode, empty files and directories, oversize rejection, canonical framing, corruption, duplicate JSON and containers, occupied outputs, cancellation and fallback integrity.
- **Synthesis.** Codex authored the retained plans from verified repository evidence. The plan records OpenAI as provider along with the scope and settings known to this run. The theorem-first reading reorders the five chapters and emits **exactly the same ZIP bytes**. Invalid and unavailable plan inputs exercised baseline fallback. The baseline still exposes the staged-append counterexample.
- **Replay.** The v1 control reproduced its published hashes. The public first-five recovery replayed all 12 fixture/codec records and two contract probes. All 12 saved program images matched byte for byte. Verification JSON matched when comparing parsed records without the fresh verifier process ID. Benchmark source SHA-256 matched `1CC959C28A65E72C8E3CEF9DBB2CC70C7CF839292D1E025F6BD36827E439434C`. The old and fresh timing samples remain separate. The Lean proof and checker output are retained as historical evidence.
- **Product Settlement.** An independently scoped publication decomposed into a 323,160-byte ZIP and a validated plan. Recovery included the two pinned selector images, the guard, mapping and history programs, and their source dependencies. Replay reproduced the retained `result.json` byte for byte at SHA-256 `E342C57C9CD24CE057E0665EB75CBFBF595309406B6AFFB2190897F396558B70`. The current core suite and all 14 milestone-accounting cases passed separately.
- **Browser.** Playwright 1.63.0 ran Chromium 153.0.8010.12 and Firefox 155.0 against the generated files over offline `file://` and loopback HTTP. Both exercised exact HTML, ZIP and binary downloads, all chapter links, the checked and wrapping tables, escaped CRLF, the two buffer histories, JSON Pointer navigation, the file filter, keyboard activation, narrow layout and script-free recovery text. Offline runs made zero external requests.
- **Windows.** The optional WPF viewer built with WebView2 SDK 1.0.4370.26. Its installed-runtime probe opened both publications via separate virtual HTTPS origins and profiles, rejected an unapproved navigation and confirmed profile state isolation. The headless verifier also rejected changed markup and forged envelope data. The runtime was present for these runs.
- **Donor.** The seven ledger paths and the Apache 2.0 license are present at the pinned OpenMotion commit. The new publisher carries no upstream components. [Component assessment](../donor-review.json) · [Pinned license](https://raw.githubusercontent.com/nexu-io/openmotion/975fb3bcb98f1777781fb4c738902d36e32c8c46/LICENSE)

The near-limit probe used a 40,897,963-byte ZIP. Timings are single runs and include browser automation. The reported Chromium heap figure is a sample after archive download, with no corresponding Firefox reading.

| Browser | Corpus startup / filter | Near-limit startup / filter | Near-limit ZIP download and comparison | Browser-reported JS heap |
| --- | ---: | ---: | ---: | ---: |
| Chromium | 119 / 22 ms | 288 / 15 ms | 305 ms | 44,700,000 bytes |
| Firefox | 291 / 23 ms | 212 / 20 ms | 342 ms | Unavailable |

The browser and native probes cover the listed behaviors on Windows. A fresh Lean checker invocation, a missing-runtime host run and an independent non-Windows build remain outside these observations.

## Reproduce

Run from the repository root. Set an unused location for each output.

```powershell
$lab = 'experiments/0016-PortableArtifacts'
$pub = 'src/Weightless.Publish'
dotnet run -c Release --project "$lab/v1" -- check "$lab/evidence-v1/initial.html"
dotnet run -c Release --project "$lab/v2" -- artifacts/artifact-checks
dotnet run -c Release --project $pub -- pack "$lab/v2/all.scope.json" --plan "$lab/v2/all.plan.json" --output artifacts/all-copy.html --strict --strict-plan
dotnet run -c Release --project $pub -- import-pilot "$lab/evidence-v1/initial.html" --plan "$lab/v2/initial.plan.json" --output artifacts/first-five-copy.html --strict-plan
dotnet run -c Release --project $pub -- verify "$lab/evidence-v2/all-experiments.html" --json
dotnet run -c Release --project $pub -- render "$lab/evidence-v2/initial-experiments.html" --plan "$lab/v2/theorem-first.plan.json" --output artifacts/theorem-first.html --strict-plan
dotnet run -c Release --project $pub -- unpack "$lab/evidence-v2/initial-experiments.html" --output artifacts/first-five-recovery
dotnet run -c Release --project $pub -- pack "$lab/v2/product.scope.json" --plan "$lab/v2/product.plan.json" --output artifacts/product-settlement.html --strict-plan
dotnet run -c Release --project $pub -- unpack artifacts/product-settlement.html --output artifacts/product-recovery
```

In `artifacts/first-five-recovery/evidence`, run `dotnet run -c Release --project src/Weightless -- suite artifacts/replay`. In `artifacts/product-recovery/evidence`, run `dotnet run -c Release --project experiments/0013-ProductSettlement/v1 -- artifacts/replay`.

For browser verification, make Playwright 1.63.0 and its Chromium and Firefox browsers available to Node, then run the browser check. Set `WEIGHTLESS_PLAYWRIGHT` to the Playwright module path if it is installed outside normal Node module resolution. The script also accepts optional screenshot and near-limit HTML paths.

```powershell
node "$lab/v2/browser-check.cjs" "$lab/evidence-v2/all-experiments.html" "$lab/evidence-v2/initial-experiments.html"
dotnet run -c Release --project src/Weightless.Viewer -- --probe "$lab/evidence-v2/initial-experiments.html" "$lab/evidence-v2/all-experiments.html"
```

[Independent recovery without the publisher](../../../docs/EXPERIMENT-PUBLICATION.md#independent-recovery)
