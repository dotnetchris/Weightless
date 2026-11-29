# Agent handoff for reducing the practical program images

**Start with the guard bounds.** Two small constants account for eight bytes in the 39-byte guard image. Changing one field encoding gives a six-byte prediction that an agent can test without changing the guard contract. Then try the repeated receiver names in the map and the typed argument slots in the history program. Each proposal below can be tested independently.

## Establish the baseline

Start from the public inputs at `bad4eff` or a descendant containing the same retained images. Run these from the repository root with the .NET 10 SDK.

```sh
dotnet run -c Release --project experiments/0013-ProductSettlement/v1 -- artifacts/labs
dotnet run -c Release --project experiments/0014-PracticalImageSize/v1 -- artifacts/labs
```

Both routes should report `tested (checks passed)`. The size experiment produced the following complete files. Each zlib stream contains its own two-byte header and four-byte checksum. A payload must save at least seven bytes for that stream to shrink the program.

| Canonical program | Raw v1 | DEFLATE payload | Complete zlib | Smallest existing file | Proposed file size, before shared costs |
| --- | ---: | ---: | ---: | ---: | ---: |
| Ordered Add guards | 39 B | 34 B | 40 B | 39 B raw | 33 B |
| Two-property map | 154 B | 111 B | 117 B | 117 B zlib | 114 B |
| Array-to-list history | 31 B | 29 B | 35 B | 31 B raw | 28 B |

The rightmost column is a **prediction** assuming a new version byte of the same width and only the specified field changes. A Roslyn Release compilation of the C# references produced 48 and 28 instruction bytes for the two guard forms, 26 for the map and 35 for history. Those counts exclude method headers, metadata and callees. Use Roslyn to identify which choices the decoder can recover from types and symbols. Use saved complete images for the size verdict. [Measured files and behavior](../experiments/0014-PracticalImageSize/evidence-v1/result.json) · [Accounting rules](../GOALS.md#how-we-will-recognize-tenfold-compaction)

## 1. Guards — spend fewer bytes on small signed bounds

**Change.** Roslyn sees either two conditionals with explicit throws or two calls to `ThrowIfLessThan<int>`. The v1 importer already lowers both to identical ordered records. Keep that importer and the 18-byte checked Add. In a sibling codec, replace each four-byte little-endian bound with a signed Int32 encoded using ZigZag and an unsigned variable-length integer. Each `-1` then takes one byte. Keep the operand, diagnostic name and order independently decodable. Predicted file saving: `2 × (4 − 1) = 6 B` against raw v1. [Guard binder](../experiments/0010-AddInputGuards/v1/GuardBinding.cs) · [Fields and validation](../experiments/0010-AddInputGuards/v1/GuardCodec.cs)

**Deciding cases.** Reimport both C# methods and replay the 36 input pairs for each. Both forms should still produce one wire image. On `(-2, -3)` the first fault identifies `a = -2`; reversing only the stored guards must identify `b = -3`. Raising the first bound to zero must reject `(-1, 0)`, and admitted inputs `(int.MaxValue, 1)` must still overflow. Round-trip bounds at `-65, -64, 63, 64` and both Int32 extremes. A five-byte extreme can grow a record; report that cost for the changed bound against v1 encoding the same bound. [Reference and controls](../experiments/0010-AddInputGuards/README.md)

## 2. Mapping — keep the bindings and encode their common prefix once

**Change.** Roslyn resolves two getter/setter pairs. The v1 map spends 140 of 154 bytes identifying receivers and members. Its two receiver names start with the same 41 UTF-8 bytes, `Weightless.Research.PropertyMapping.Stock`. Store the first name in full. Encode the second as a one-byte prefix length referring to the first name, a one-byte suffix length, and the remaining bytes. Reconstruct and validate both full names before using the existing accessor bindings. This recovers 41 repeated bytes at the cost of one additional length byte. A predicted **114 B** saves 40 B against raw v1 but only **3 B** against the deployable 117-byte zlib file. Try this self-contained form first. [Roslyn mapping binder](../experiments/0011-PropertyMapping/v1/MappingBinding.cs) · [Schema and assignment format](../experiments/0011-PropertyMapping/v1/MappingCodec.cs)

**Deciding cases.** Replay the two-row session, including identity on return. Starting from `(8, 4)`, applying `(17, -2)` must leave `(17, 4)` visible through the caller's original reference when the second setter throws. Reversing only the assignment order must leave `(8, 4)`; swapping getter IDs on the successful `(17, 3)` update must write `(3, 17)`. Reject a prefix length beyond the previous name. If extending this into a shared symbol table, measure the first map with the full table and the marginal cost of a second independently authored map. Report the collection size at which sharing first beats separately encoded maps. [Mapping outcomes](../experiments/0011-PropertyMapping/evidence-v1/result.json)

## 3. History — recover fixed slots from the typed signature

**Change.** Roslyn binds one array loop, one checked addition and one `List<int>.Add`. The 31-byte v1 image already stores the loop body once for any input length. Its decoder also requires precisely slots `0, 1, 2` for `(int opening, int[] deltas, List<int> history)`. Give the sibling format that same typed signature and derive those three slots on decode. Keep the opcodes, append operand, append timing and 18-byte checked Add unchanged. The predicted **28 B** comes from three omitted slot bytes. Reuse the v1 plan and executor so the experiment isolates the representation change. [History plan and slot validation](../experiments/0012-BalanceHistory/v1/HistoryCodec.cs)

**Deciding cases.** Run the seven original C# cases, including empty input, 257 deltas and overflow after one successful append. On opening `10`, deltas `[3, 0, -2]` and initial history `[90]`, changing the stored append operand must preserve return value `11` and change the list from `[90, 13, 13, 11]` to `[90, 3, 0, -2]`. On opening `int.MaxValue - 1` and deltas `[1, 1]`, delaying writes must change the list visible after overflow from `[90, int.MaxValue]` to `[90]`. If a Roslyn importer is used, bind the changed source too and verify that its append operand reaches the saved image. [Reference and controls](../experiments/0012-BalanceHistory/README.md#v1-results)

## Settle the result

1. **Keep the comparisons additive.** Use a sibling of the cross-lab size experiment, such as `experiments/0014-PracticalImageSize/v2/` with `evidence-v2/`. The practical labs' existing v2 briefs cover separate behavior and import questions. Reopen candidate files in a fresh process, execute them against the C# references, and run the inventory workflow and changed-image controls through the candidate decoders. Keep the images, outcomes, first discrepancy and replay command. [Inventory checks](../experiments/0013-ProductSettlement/v1/InventoryWorkflow.cs) · [Contribution workflow](../CONTRIBUTING.md)
2. **Beat the strongest existing choice.** Across the three canonical programs the raw files total 224 B and the separate zlib files total 192 B. Choosing the smaller retained file for each gives **187 B** before any selector or manifest. Reopen that mixed selection as a control. Compare under the same loading contract and count any format tags, indexes or routing data each side needs. Count one deployment of each program. Keep mutation controls outside that total.
3. **Charge the decoder.** Save the deployable decoder extension or vocabulary required beyond the common host and measure its bytes once per collection. Report standalone first-use cost, marginal image bytes and the fully charged total. The three field changes predict **175 B of image data**, only **12 B** below the 187 B comparison. With equal routing costs, 12 B of added shared material would consume the entire lead. If sharing is needed to break even, test additional distinct programs with a baseline for each.
4. **Test shared arithmetic separately.** The guard and history files end in the same 18-byte checked Add. A collection with one stored copy could recover at most 18 B across that pair before references, framing and decoder costs. Compare a bundle with and without sharing under the same entry lookup contract. Verify checked overflow on both paths. Report the bundle result alongside the independently loadable file results.
5. **Publish the measured direction.** For each canonical program and the collection, report baseline and candidate bytes, charged shared bytes, signed bytes and percentage saved, and caller-behavior verdict. A reduction requires a positive saving under the declared accounting and matching caller observations. Retain ties, growth and counterexamples. These are development fixtures; freeze the vocabulary and evaluate fresh held-out programs for the tenfold milestone. [Research goals](../GOALS.md)
