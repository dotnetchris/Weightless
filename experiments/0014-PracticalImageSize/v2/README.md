# Native practical image size

The three compact files use **175 bytes**, down **12 bytes (6.42%)** from the strongest retained v1 combination. Deploying their measured decoder raises the total to **6,831 bytes**. The mixed v1 files, compact files, and both bundle variants agreed with the C# references on the tested inputs. The fresh-process replay passed **575 checks** covering byte recovery, caller behavior, and controls. [Full retained record](../evidence-v2/result.json)

## Independent files

| Program | Strongest v1 | Compact v2 | Image bytes saved | Percent saved | Caller behavior |
| --- | ---: | ---: | ---: | ---: | --- |
| Ordered Add guards | 39 raw | 33 | +6 | +15.38% | Tested |
| Two-property map | 117 zlib | 114 | +3 | +2.56% | Tested |
| Array-to-list history | 31 raw | 28 | +3 | +9.68% | Tested |
| **Collection** | **187** | **175** | **+12** | **+6.42%** | **Tested** |

The guard encodes each `-1` bound in one byte with ZigZag and an unsigned variable-length integer. The map stores the first full receiver name and reconstructs the second from its 41-byte common prefix and remaining suffix. It saves 40 bytes against the 154-byte raw map. The history decoder recovers slots `0, 1, 2` from the fixed typed signature and reads the stored append operand and timing. The original typed decoders validate the recovered v1 fields before execution. [Mixed v1 files](../evidence-v2/independent/mixed/) · [Compact v2 files](../evidence-v2/independent/compact/)

Both sides assume .NET 10, its built-in zlib support, raw/zlib header dispatch, and the v1 typed decoders, interpreter, and CLR bindings. The caller supplies a directory and uses the same three known filenames on either side. The image headers provide the format tags. Framing and bindings are included in the file sizes. The baseline uses zero added shared bytes. Compact v2 uses one **6,656-byte** Release DLL for all three formats. The table charges that DLL once for whichever program or collection is deployed first. After deployment, adding the guard, map, or history costs 33, 114, or 28 bytes respectively. [Measured compact decoder](../evidence-v2/PracticalImageDecoder.dll)

| Deployment | Baseline bytes | Charged bytes | Bytes saved | Percent saved |
| --- | ---: | ---: | ---: | ---: |
| Guard alone | 39 | 6,689 | −6,650 | −17,051.28% |
| Map alone | 117 | 6,770 | −6,653 | −5,686.32% |
| History alone | 31 | 6,684 | −6,653 | −21,461.29% |
| **Collection** | **187** | **6,831** | **−6,644** | **−3,552.94%** |

## Shared checked Add

Both bundles have the same fixed entry order and the same 28 bytes of framing and lookup data. Each entry describes two ranges by offset and length. In the shared file, the guard and history ranges point to one 18-byte copy of checked Add. The same reader handles both files. The guard still overflows on an admitted `(int.MaxValue, 1)`, and the history still exposes its first append after the second addition overflows. Both bundles passed the inventory replay. [Unshared bundle](../evidence-v2/bundles/unshared.wlp) · [Shared bundle](../evidence-v2/bundles/shared.wlp) · [Measured bundle decoder](../evidence-v2/PracticalBundleDecoder.dll)

| Bundle comparison | Unshared bytes | Shared bytes | Bytes saved | Percent saved |
| --- | ---: | ---: | ---: | ---: |
| Complete bundle files | 203 | 185 | +18 | +8.87% |
| With both decoders charged once per bundle | 11,979 | 11,961 | +18 | +0.15% |

The deployable shared bundle uses **11,961 bytes**, growing by **11,774 bytes** against the 187-byte independent v1 deployment. The bundle reader contributes 5,120 bytes to each bundle deployment.

## Behavior and counterexamples

- Roslyn bound both guard sources to the same 33-byte image. Each source was compared on the original 36 pairs. On `(-2, -3)` the original reports `a = -2` and the reversed guards report `b = -3`. Raising the first bound rejects `(-1, 0)`. The first bound took 2, 1, 1, and 2 bytes for `-65, -64, 63, 64` respectively. Both Int32 extremes took 5 bytes, growing that field by 1 byte against v1. [Saved boundary images](../evidence-v2/guard-boundaries/)
- The two-row mapping session preserved returned identity and caller-visible state. Applying `(17, -2)` to `(8, 4)` leaves `(17, 4)` on rejection. Reversing the setters leaves `(8, 4)`. Swapping getters writes `(3, 17)` for `(17, 3)`. The loader rejected an oversized receiver prefix and an altered reconstructed name. [Malformed images](../evidence-v2/malformed/)
- The history matched all seven original C# cases, including the 257-delta input. Appending deltas keeps return value 11 and changes the caller's list from `[90, 13, 13, 11]` to `[90, 3, 0, -2]`. Deferring appends changes the list after late overflow from `[90, int.MaxValue]` to `[90]`. The inventory replay exercised its seven cases and seven changed-image controls. [Saved mutation controls](../evidence-v2/controls/)

## Amortization on five more programs

Five separately authored checked-Add programs were compared against their own smaller raw or zlib v1 encoding. All matched their C# references. The candidate with two extreme bounds grew by two bytes. [C# sources](AdditionalGuards.cs) · [Saved images](../evidence-v2/additional-guards/)

| Program | Baseline bytes | Compact bytes | Bytes saved | Percent saved |
| --- | ---: | ---: | ---: | ---: |
| Stock receipt | 51 | 45 | +6 | +11.76% |
| Meter correction | 54 | 48 | +6 | +11.11% |
| Reserve allocation | 54 | 49 | +5 | +9.26% |
| Ledger carry | 48 | 47 | +1 | +2.08% |
| Saturated start | 48 | 50 | −2 | −4.17% |
| **Additional cohort** | **255** | **239** | **+16** | **+6.27%** |

With the three canonical programs included, eight images save 28 bytes before decoder cost and grow from 442 to 7,070 bytes after charging it. A further two-guard program can save at most six bytes with this encoding. Even at that maximum, positive savings would require **at least 1,105 further distinct programs**. This is a lower bound for the measured decoder and encoding. The tested programs are development fixtures. [Held-out evaluation rules](../../../GOALS.md#how-we-will-recognize-tenfold-compaction)

## Replay

From the repository root with the .NET 10 SDK, run the experiment. SDK 10.0.401 on Windows generated the retained evidence and reproduced all 52 files byte for byte in a second source tree.

```sh
dotnet run -c Release --project experiments/0014-PracticalImageSize/v2 -- artifacts/labs
```

Expect `practical-image-size/v2 tested (checks passed)`. The command publishes to `artifacts/labs/0006-v1/practical-image-size/v2/`. Its child process opens the saved files and loads the exact decoder binaries included in the byte totals. The retained record includes file hashes, expected and actual observations, and the first discrepancy field. [Evidence directory](../evidence-v2/) · [Handoff](../../../docs/PRACTICAL-SIZE-HANDOFF.md)
