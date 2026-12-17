# Agent handoff for 0017 Arithmetic Sequencing

**Can a compact program discard the order of its arithmetic operations and still keep its promises to the caller?** Start with two instructions. Reverse them while keeping both operands fixed. Then change one operand to recover the original mathematical function and see which callers can still tell the difference.

## Settlement

[All four proposed versions and a fifth comparison](../experiments/0017-ArithmeticSequencing/README.md) now have retained evidence. An unordered inventory loses the distinction between 13 and 16 at input 5. Storing the ordered body once recovers 170 after four repeats. Grouping the same operations gives 272.

**A change of order can preserve a checked computation without widening.** For this body, moving five units before the multiplication gives `(x + 5) * 16 + 10`. It matches all checked returns and exception types. Four inputs still distinguish the faulting operation. On a host with both existing codecs, keep the 12-byte checked repeat when the caller observes that operation. The wrapping program alone shrinks from 12 to 11 bytes. [V5 witnesses and accounting](../experiments/0017-ArithmeticSequencing/evidence-v5/result.json)

The original predictions follow. For a further comparison, test whether this shift works for a different body. A useful negative control is `checked((x + 3) * 0)` at `int.MaxValue`. The final mathematical value is zero, but the first Add faults. Any rule based only on the final range must account for this case.

## Starting point

Use the controls from `7a4e9a80a5a7b9aaefc9baccfcd7baa3caf24faf` or a descendant with the same evidence. Work in `experiments/0017-ArithmeticSequencing/`. Preserve the existing graph formats, interpreters, labs and evidence.

- [Settlement](SETTLEMENT-2026-11-23.md) exchanged two already evaluated operands of a single Add. Here each operation consumes the preceding result. Reversing them changes which value flows into the next operation.
- [Addition](../experiments/0001-Addition/README.md) supplies the intermediate overflow precedent. [Effect Order v3](../experiments/0009-EffectOrder/README.md#v3-experiment) shows why observing the faulting operation can change an equivalence verdict.
- [Capacity v3](../experiments/0007-Capacity/README.md#v3-experiment) encoded 4,095 checked Adds in 21 bytes by recovering their order from a run. Its [decoder](../experiments/0007-Capacity/v3/RunPackedCodec.cs) is the starting point for ordered repetition.

## V1 · Can the same operations describe different programs?

Use one signed `Int32` input `x` and an accumulator initially equal to it. Execute left to right. Apply the selected overflow policy to **every** operation. The caller observes a returned `Int32` or the exception type. There are no caller-owned writes. Record intermediate values and the first faulting operation for diagnosis, separate from this verdict.

| Program | Ordered operations | Independent C# expression | Intermediate at 5 | Return at 5 |
| --- | --- | --- | ---: | ---: |
| A | Add 3, multiply by 2 | `(x + 3) * 2` | 8 | 16 |
| B | Multiply by 2, add 3 | `(x * 2) + 3` | 10 | 13 |
| C | Multiply by 2, add 6 | `(x * 2) + 6` | 10 | 16 |

**Prediction.** An encoder that keeps only the operation counts and operands collapses A and B. Save both ordered images and a deliberately regrouped control. Require the control to expose the wrong result at 5 under both policies. A single pair of different returns refutes the claim that the inventory suffices. A and C test the converse in v2.

1. Write direct C# references with explicit `checked` and `unchecked` expressions. Keep them independent of the decoder and of any rewrite rule. Include an Add-only control that swaps `+3` and `+6` on ordinary inputs.
2. Give the lab its own versioned encoding of an ordered sequence of Add and Multiply instructions with signed operands and an overflow policy. The [v1 graph](GRAPH-FORMAT-V1.md) has no Multiply opcode. For an existing runnable comparator, lower doubling to `Add(t, t)` on the already computed value and use the smallest applicable packed or run image. Both policies give the same result or overflow for doubling. Keep the C# oracle as multiplication.
3. Save, reopen in a fresh process, decode and execute each image against its **own** reference. Check ordered reconstruction and byte-identical re-encoding for each lossless codec. Reject truncated records and unknown operations. Then compare A against B and C separately. A correctly decoded B should disagree with A at 5.
4. Include `0`, `5`, `-1`, both `Int32` extremes and the boundary cases below. Retain the input, policy, expected and actual observations, trace, image and first disagreement for each claim. A broken reference check or a control that cannot distinguish A from B fails the harness.

## V2 · When can a rewrite change the order?

Compare A with C. Both compute `2x + 6` over the integers and modulo 2³². Predict agreement for every wrapping input. Under checked arithmetic, derive the valid input interval for **each intermediate** and intersect them for each program.

| Checked input | A | C | What it tests |
| ---: | ---: | ---: | --- |
| −1,073,741,828 | Overflow at Multiply | Overflow at Multiply | Both fail below A's range |
| −1,073,741,827 | −2,147,483,648 | Overflow at Multiply | First successful A |
| −1,073,741,825 | −2,147,483,644 | Overflow at Multiply | Last success unique to A |
| −1,073,741,824 | −2,147,483,642 | −2,147,483,642 | First successful C |
| 1,073,741,820 | 2,147,483,646 | 2,147,483,646 | Last shared success |
| 1,073,741,821 | Overflow at Multiply | Overflow at Add | Same exception type, different operation |

Predict exactly three distinguishing checked inputs under the v1 contract, from −1,073,741,827 through −1,073,741,825 inclusive. Test all three and both neighbors of every boundary. Implement a guard that selects C only where it preserves A, falling back to A elsewhere. Report admissions, refusals and the first admitted mismatch. Repeat with the faulting operation included in the contract. Revisit every admission where both programs throw. State any proof's arithmetic model and assumptions separately from sampled agreement.

## V3 · How cheaply can the decoder recover repetition?

Encode `Repeat(n, [Add 3, Multiply 2])` with the body stored once. Require exact expansion into the original ordered instructions. At `x = 5` and `n = 4`, predict successive results **16, 38, 82, 170**. Grouping all four additions before all four multiplications gives **272**. Retain that changed program as a negative control.

Compare with explicit v1 sequences and the best applicable existing encoding. Include 0, 1, 2, 4, 127 and 128 repetitions, an interrupted pattern and a homogeneous Add run. Measure the first saving after framing, body, count and fallback costs. Test a late checked overflow and reject malformed counts or bodies before unbounded expansion. Report any case where compression loses.

## V4 · Can a derived function replace the sequence?

For four repetitions, compare the v3 image with `16 * x + 90`. Predict wrapping agreement. At `x = -134217729`, the checked sequence should return `-2147483574` while the direct multiplication overflows. Test a guarded or widened alternative against the original stepwise faults. Record which observations the replacement preserves and charge any guard, fallback and extra decoder support. This version allows structural differences under the declared caller contract.

## Replay and publication

Follow the [lab runner convention](LAB-HANDOFF.md#publishing-a-sibling-version). Import [LabRoute.props](../experiments/0006-Settlement/support-v1/LabRoute.props) and call `LabRun.Run` with `arithmetic-sequencing` and the version number. Use the .NET 10 SDK from the repository root. The first command replays the existing control. The second is the required entry point once v1 exists.

```powershell
dotnet run -c Release --project experiments/0007-Capacity/v3 -- artifacts/labs
dotnet run -c Release --project experiments/0017-ArithmeticSequencing/v1 -- artifacts/labs
```

- Retain the original outputs from `artifacts/labs/0006-v1/arithmetic-sequencing/v1/` in the lab's `evidence-v1/`. Document the fresh-process replay, parent, claims and verdicts in the lab README. Use sibling versions for subsequent work. Run the new route explicitly because the parent [verification script](../.github/verify.ps1) enumerates labs only through 0014 in its LabRun loop.
- Report **tested** for observed agreement, **refuted** for a witnessed false claim and **failed** for broken checks. A reproduced counterexample can pass the checks. Keep the behavior verdict beside the [complete size comparison](../CONTRIBUTING.md#what-a-reviewer-needs). Name the common host, show both byte counts, bytes and percentage saved, and shrink, tie or growth. Charge shared extensions once per collection. Compare encodings of the same behavior and keep changed programs out of the savings calculation.
- After each replay, [publish and verify an offline HTML Anything comparison](EXPERIMENT-PUBLICATION.md#after-each-run). Put expected and decoded observations side by side by input and policy. Show where traces first diverge, which differences the caller observes, and the size accounting. Link readouts to retained evidence and include the verified HTML and digest in the handoff or PR. Keep these development fixtures separate from the [frozen-vocabulary holdout](../GOALS.md#how-we-will-recognize-tenfold-compaction).
