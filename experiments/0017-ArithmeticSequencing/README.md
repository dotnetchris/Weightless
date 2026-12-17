# 0017 Arithmetic Sequencing

Can an image discard the order of Add and Multiply when both consume the same accumulator? The experiment starts from [Capacity v3](../0007-Capacity/evidence-v3/result.json) at revision `7a4e9a80a5a7b9aaefc9baccfcd7baa3caf24faf`. The caller receives a signed `Int32` or an exception type. The programs have no caller-owned state or writes. Each operation applies the chosen overflow policy before the next operation runs. Traces record the input and outcome of each step, including the first fault.

## V1 · An operation inventory loses order

**Refuted.** A and B have the same inventory of operations and operands. Both ordered images reproduced their own C# references in a fresh process, and the inventory's canonical Add-first order reproduced A. That order made the regrouped B return **16** when B's reference returned **13**, in both overflow policies.

| Program | C# expression | First intermediate at 5 | Return at 5 |
| --- | --- | ---: | ---: |
| A | `(x + 3) * 2` | 8 | 16 |
| B | `(x * 2) + 3` | 10 | 13 |
| C | `(x * 2) + 6` | 10 | 16 |
| Add-only control, forward | `(x + 3) + 6` | 8 | 14 |
| Add-only control, reversed | `(x + 6) + 3` | 11 | 14 |

The fresh-process check reopened each saved image, verified the decoded order and byte-identical re-encoding, and compared 156 program/input/policy cases per codec against independent checked and unchecked expressions. The WAS decoder rejected all 17 malformed probes and round-tripped both signed operand extremes. The Add-only control agreed on all three ordinary inputs. A and C first diverged internally at step 1 even when their returns matched. At checked input `-1073741827`, A returned `-2147483648` and C overflowed in Multiply. At `1073741821`, both threw `OverflowException`, with A faulting in Multiply and C in Add. [V1 observations, image hashes and controls](evidence-v1/result.json)

WAS v1 starts with `57 41 53 01`, then an overflow byte, a shortest base-128 count, and that many ordered records. Each record stores the opcode (`01` Add, `02` Multiply) and a shortest base-128 ZigZag-encoded signed operand. The accumulator starts at the single input. The graph comparator lowers doubling to Add of the already computed accumulator with itself, interns identical literals and uses the smaller of packed v1 and Capacity v3's run format. The direct references express multiplication.

| Comparison on .NET 10 with the packed and run graph host | Baseline | WAS | Bytes saved | Percent saved | Result |
| --- | ---: | ---: | ---: | ---: | --- |
| Each A, B or C image, either policy | 27 | 10 | 17 | 62.96% | Shrink |
| Six distinct images | 162 | 60 | 102 | 62.96% | Shrink |
| Same collection with WAS decoder and evaluator source once | 162 | 5,233 | −5,071 | −3,130.25% | Growth |

The packed and run formats tie for all six images. The table charges 5,173 bytes for the new decoder and evaluator under source distribution on the common SDK. The inventory and Add-only controls are excluded from savings. [Codec and evaluator](support/SequenceCodec.cs) · [V1 replay set](evidence-v1/)

## V2 · A guard can preserve either contract

**Tested.** A and C both compute `2x + 6` in the ring of integers modulo 2³². Under unchecked arithmetic this proves agreement for every signed input. Checked arithmetic instead tests every intermediate against `Int32` bounds. The proof uses mathematical integers for the interval bounds and assumes deterministic, effect-free execution.

| Program | Step condition | Valid inputs before intersection |
| --- | --- | --- |
| A | `x + 3` fits | −2,147,483,648 through 2,147,483,644 |
| A | `2(x + 3)` fits | −1,073,741,827 through 1,073,741,820 |
| C | `2x` fits | −1,073,741,824 through 1,073,741,823 |
| C | `2x + 6` fits | −1,073,741,827 through 1,073,741,820 |

The checked intersection starts at −1,073,741,827 for A and −1,073,741,824 for C, with the same last input of 1,073,741,820. The outcome-only guard refuses exactly the three inputs where A succeeds and C faults. Adding the stable fault operation to the contract also refuses 1,073,741,821 through 1,073,741,823 (A faults in Multiply and C in Add) and 2,147,483,645 through 2,147,483,647 (A faults in Add and C in Multiply). The guard admits both-throwing ranges where the named operation agrees, regardless of its step number. All sampled admissions and fallbacks matched the corresponding A contract. The retained interval partition accounts for all checked inputs, and the samples include both neighbors of every boundary. [V2 partition, witnesses and decoded traces](evidence-v2/result.json)

For the checked deployment on the common WAS v1 host, A alone takes 10 bytes. The guard needs both 10-byte images. The images therefore grow to 20 bytes (−10 bytes saved, −100%). Adding 1,873 bytes of guard source once gives 1,893 bytes (−1,883 bytes saved, −18,830%). [Guard](v2/Guard.cs)

## V3 · One repeat record recovers the original order

**Tested.** The decoder recovered the exact ordered instructions. At 5, the four repetitions finished at **16, 38, 82 and 170**. The grouped negative control returned **272** under both policies. Checked input `134217723` first overflowed at step 8, Multiply, with an accumulator of `1073741829` entering that step.

WAR v1 starts with `57 41 52 01`, the policy byte and a mode byte. Mode 0 stores the length and records of a literal sequence. Mode 1 adds the repetition count before the body length and stores the ordered body once. Counts use shortest base-128 fields. Expansion is bounded to 4,096 operations and the decoder checks the declared counts and available bytes before allocating the body. Zero repeats of a nonempty body expand to the identity program.

| Fixture | Explicit WAS | Selected WAR | Smallest graph, checked / wrapping |
| --- | ---: | ---: | ---: |
| 0 alternating repetitions | 6 | 7 | 13 / 13 |
| 1 alternating repetition | 10 | 11 | 27 / 27 |
| 2 alternating repetitions | 14 | 12 | 35 / 35 |
| 4 alternating repetitions | 22 | 12 | 51 / 51 |
| 127 alternating repetitions | 515 | 12 | 1,228 / 1,228 |
| 128 alternating repetitions | 519 | 13 | 1,239 / 1,239 |
| Interrupted pattern | 24 | 25 | 61 / 61 |
| 128 Adds | 263 | 11 | 26 / 534 |

Two alternating repetitions are the first saving, 2 bytes (14.29%). The literal fallback grows by 1 byte at zero, one and the interruption. Across the 16 images, the best WAR form uses 206 bytes versus 2,746 for WAS (2,540 saved, 92.5%) and 5,868 for the smallest graph forms (5,662 saved, 96.49%). On the common .NET 10 packed/run host, WAR source adds 3,199 bytes once relative to WAS deployments, giving 3,405 bytes (659 bytes of growth, 24%). Against the graph-only host, charging the WAS evaluator too gives 8,578 bytes (2,710 bytes of growth, 46.18%). [V3 size accounting, rejections and traces](evidence-v3/result.json)

## V4 · A widened function preserves the outcome

**Tested for widening and guarded fallback. Refuted for direct checked evaluation.** Four applications of `2x + 6` give `16x + 90` in the ring of integers modulo 2³². At checked input `-134217729`, the repeat returns **−2,147,483,574** and direct evaluation throws in `16 * x`. Direct checked evaluation rejects five inputs on the low side that the ordered program accepts.

| Checked execution | First valid input | Last valid input | Fault on the late-overflow probe `134217723` |
| --- | ---: | ---: | --- |
| Original four repeats | −134,217,733 | 134,217,722 | Multiply at step 8 |
| Direct `16 * x + 90` | −134,217,728 | 134,217,722 | Add at step 2 |
| Int64 calculation and checked narrowing | −134,217,733 | 134,217,722 | Narrowing |
| Widened calculation with guarded fallback | −134,217,733 | 134,217,722 | Multiply at step 8 |

Over the integers, every step is an affine function of the original input. Intersecting the eight prefix intervals yields exactly the interval of the final Multiply. Widening therefore preserves every checked return or exception type. The guarded image takes the widened path on all 268,435,456 successful checked inputs and runs the original WAR image on the remaining 4,026,531,840 inputs, preserving its fault operation and step number. Independent C# probes cover both neighbors of the prefix bounds. [Prefix intervals, proof assumptions and replayed alternatives](evidence-v4/result.json)

WAF v1 stores `57 41 46 01`, the overflow policy, the evaluation mode, and the Multiply and Add operand records. The direct and widened images use 11 bytes each. Checked guarded mode adds eight bound bytes, one fallback-length byte and the full 12-byte WAR fallback, giving 32 bytes.

| Two deployments on the common WAS/WAR host | Original WAR | WAF | Bytes saved | Percent saved | Result |
| --- | ---: | ---: | ---: | ---: | --- |
| Return or exception type | 24 | 22 | 2 | 8.33% | Shrink |
| Also preserve fault operation | 24 | 43 | −19 | −79.17% | Growth |
| Return or exception type with WAF source | 24 | 5,086 | −5,062 | −21,091.67% | Growth |
| Also preserve fault operation with WAF source | 24 | 5,107 | −5,083 | −21,179.17% | Growth |

Each collection charges the 5,064 bytes of added decoder and evaluator source once. The changed checked-direct program is excluded from equivalent size comparisons. [WAF decoder and execution](v4/DerivedCodec.cs)

## V5 · A checked rewrite with the existing instructions

**Tested.** The four repeats can run as `checked((x + 5) * 16 + 10)` using the original WAS evaluator. The expression keeps every return or exception type. Its 12-byte image ties the ordered WAR program. If the caller observes which operation throws, keep the checked WAR image. [V5 code](v5/Program.cs) · [Saved images and comparisons](evidence-v5/result.json)

Why five? Write the same integer function as `16(x + k) + (90 − 16k)`. For the multiplication to succeed, `x + k` must lie between −134,217,728 and 134,217,727. The lowest successful original input requires `k ≥ 5` and the highest requires `k ≤ 5`. With five, the first Add and Multiply fit throughout that interval and the final Add gives the original value. Outside the interval the mathematical result is out of range, so some checked operation must throw. This reasoning depends on the prefix intersection established in v4.

| Checked input | Four repeats | Shift by 4 | Shift by 5 | Shift by 6 |
| ---: | ---: | ---: | ---: | ---: |
| −134,217,733 | −2,147,483,638 | Multiply overflows | −2,147,483,638 | −2,147,483,638 |
| 134,217,722 | 2,147,483,642 | 2,147,483,642 | 2,147,483,642 | Multiply overflows |

The replay compares 228 cases with C# across five images. For the full-domain argument, each prefix has the form `ax + b` with positive `a`. Split the input range wherever a prefix enters or leaves the signed range. Within each interval the first failing operation is constant, and all successful programs have final coefficients 16 and 90. For shift five, the original fails in Add and the replacement in Multiply at **536,870,907** and **1,073,741,820**. The reverse happens at **2,147,483,643** and **2,147,483,644**. These are the only four differences under the operation contract. Step numbers remain diagnostic.

| Caller contract | Wrapping selection | Checked selection | Two WAR images | Selected bytes | Saved |
| --- | --- | --- | ---: | ---: | ---: |
| Return or exception type | Direct WAS, 11 B | Shift by 5, WAS, 12 B | 24 | 23 | 1 B (4.17%) |
| Also observe the faulting operation | Direct WAS, 11 B | Original WAR, 12 B | 24 | 23 | 1 B (4.17%) |

The common .NET 10 host already reads WAS and WAR. Build-time selection adds zero shared bytes. All savings come from wrapping arithmetic. The v4 outcome pair saves another image byte but requires 5,064 bytes of additional source on this host. The shifted checked form shows how to remove five arithmetic steps at equal image size. Execution time was not measured.

**Why 12 bytes is minimal within checked WAS v1.** The frame takes six bytes and each instruction takes at least two. A shorter program has at most two instructions. The successful results at 0 and 1 require an intercept of 90 and slope of 16. Two Adds or two Multiplies cannot provide both. Add then Multiply would require an integer `k` with `16k = 90`. Multiply then Add forces the direct expression that v4 refuted. This bound applies to the declared instruction set and policy.

## Replay

Use the .NET 10 SDK from the repository root. Each LabRun version stages its images, invokes a separate `dotnet` process to reopen and check them, and publishes the route and its finding together.

```powershell
dotnet run -c Release --project experiments/0007-Capacity/v3 -- artifacts/labs
dotnet run -c Release --project experiments/0017-ArithmeticSequencing/v1 -- artifacts/labs
dotnet run -c Release --project experiments/0017-ArithmeticSequencing/v2 -- artifacts/labs
dotnet run -c Release --project experiments/0017-ArithmeticSequencing/v3 -- artifacts/labs
dotnet run -c Release --project experiments/0017-ArithmeticSequencing/v4 -- artifacts/labs
dotnet run -c Release --project experiments/0017-ArithmeticSequencing/v5 -- artifacts/labs
```

The v1 route reports `refuted (checks passed)`. V2 through v5 report `tested (checks passed)`. The retained controls include counterexamples to the unconditional checked rewrites. These programs are development fixtures for the [frozen-vocabulary milestone](../../GOALS.md#how-we-will-recognize-tenfold-compaction). [HTML Anything comparison](../0016-PortableArtifacts/evidence-v3/all-experiments.html#experiment-0017) · [Edition verification and SHA-256](../0016-PortableArtifacts/evidence-v3/report.md)
