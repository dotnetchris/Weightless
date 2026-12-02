# Accounting rule for the tenfold milestone

**The milestone has a pass/fail rule before it has a corpus.** A held-out collection passes when every program is represented, every represented program matches its required caller observations, and

```text
total baseline bytes >= 10 × (total candidate program bytes + shared bytes)
```

Shared bytes are the vocabulary and any decoder extension. Each is charged once per collection. An encoded program counts its complete stored size, including framing. A counted fallback contributes its stored image and the framing that routes to it. A program with neither fails the collection, and the rule withholds the ratio so the represented subset cannot stand in for the result. [Research goals](../../GOALS.md#how-we-will-recognize-tenfold-compaction)

The rule checks `charged ≤ ⌊baseline / 10⌋`. For nonnegative integers this gives exactly the same verdict as the inequality above, and it cannot overflow. The rule decides a collection from measurements that a benchmark has already made. Choosing each program's strongest baseline, replaying behavior and measuring files all happen first. [Rule](rule-v1/MilestoneAccounting.cs)

## Regression cases

Every expected count is a literal worked out by hand. The base fixture has two encoded programs: 200 + 200 = **400 baseline bytes** and 20 + 16 = **36 candidate bytes**, framing included.

| Case | Charged | Budget | Verdict | Mistake it catches |
| --- | ---: | ---: | --- | --- |
| 5-byte vocabulary | 41 | 40 | fail (ratio) | Forgetting the vocabulary counts 36 and passes |
| 4-byte vocabulary | 40 | 40 | **pass** at exactly 10× | A strict inequality, or charging the vocabulary per program (44) |
| 4-byte vocabulary and a separate 1-byte decoder extension | 41 | 40 | fail (ratio) | Charging only the first shared cost counts 40 and passes |
| Vocabulary listed twice | — | — | rejected | A shared cost entered more than once |
| Add a 100-byte program with no representation | 40 (ratio withheld) | 50 | fail (coverage) | Silently dropping the difficult program leaves the 4-byte case, which passes |
| The same program as a 100-byte fallback plus 1 framing byte | 141 | 50 | fail (ratio) | Dropping the fallback (40, passes) or its framing (140) |
| That fallback with 2,000-byte encoded programs | 141 | 410 | **pass** | Treating any fallback as an automatic failure |
| 4-byte vocabulary, one program's observations differ | 40 | 40 | fail (behavior) | Passing on size alone |
| `long.MaxValue` baseline, candidate one byte over budget | 922,337,203,685,477,581 | 922,337,203,685,477,580 | fail (ratio) | Multiplying the charged total by 10, which throws when checked and wraps to a pass when unchecked |
| The same baseline, candidate exactly at budget | 922,337,203,685,477,580 | 922,337,203,685,477,580 | **pass** | Rounding the budget up |

Four more cases reject an empty collection, a duplicate program, negative shared bytes and a zero-byte encoded program.

**Verdict: tested.** All 14 cases pass. To check the test itself, twelve defects were planted one at a time in a scratch copy of the rule. Each defect made the run exit with `failed` through the case written for it: forgetting the vocabulary, charging only the first shared cost, a strict inequality, checked and unchecked multiplication in the threshold, rounding the budget up, charging the vocabulary per program, dropping an unrepresented program, dropping a fallback program, omitting fallback framing, ignoring behavior, and publishing the ratio of a partial collection. Omitting fallback framing does not change a verdict in these fixtures. The exact charged total catches it.

## Replay

Run from the repository root with the .NET 10 SDK. Expect `milestone-accounting/v1 tested (14 cases passed)` and exit code 0.

```sh
dotnet run -c Release --project experiments/0015-MilestoneAccounting/regression-v1
```

## What this does not settle

The cases pin the accounting, not the compression claim. That needs a benchmark on a named corpus that reports the charged ratio at several collection sizes, so readers can see how shared costs amortize. Two collections of the same size can reuse a vocabulary very differently. A benchmark can link `rule-v1/MilestoneAccounting.cs` the way the product settlement links the lab codecs. A change to the rule belongs in a sibling `rule-v2/` with its own cases.
