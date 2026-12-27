# R18 qualification: keyed recursion, joins and fallbacks (V8, V7)

This report covers tasks V8 and V7 in [NodeTasks.md](NodeTasks.md), including the joins that V3 left. The base revision is the AgentGrid snapshot `03f32f80`. Measurements were taken on 26 December 2026 on one shared Windows 11 x64 developer machine with .NET 10.0.16 and .NET 11.0.1.

**R18 is not qualified yet.** The implementation builds and the packaged Native AOT check passes on both targets. The TUnit suite has not run, so there are no test results or coverage figures. See [Checks not run](#checks-not-run).

## Behavior added

### `USING KEY` recursion (V8)

- With a finite `query_memory_bytes`, keyed state stays in memory for up to a quarter of the budget. Larger state moves to four hash partitions, and each generation folds one partition at a time. Single and mutually recursive members use the same code.
- Replacement order, convergence, logical limits and reduction results are the same as in the row engine.
- `EXPLAIN` reports `recursion_execution = packed-batch-spill`.
- A component with a reduction that keeps its inputs, such as `LIST` or `MEDIAN`, stays on the row engine and reports `row`.

### Joins that V3 left (V7)

- With a finite budget, every join outside the integer batch path keeps its right input in memory for up to an eighth of the budget, then moves it to packed spill blocks. This covers INNER, LEFT, RIGHT, FULL, SEMI and ANTI joins on nullable, composite, text, collated, decimal and mixed keys, and joins on any other condition.
- `EXPLAIN` reports `join = packed key join` or `join = packed predicate join`.
- LATERAL, ASOF and POSITIONAL joins stay on the row engine and report `row`.
- These joins keep the row engine's operators while the input fits. They are bounded and can spill, but they do not use SIMD or several workers.

### Unchanged paths

Without a finite `query_memory_bytes`, plans and results are the same as before. No catalog content or file format changed, so journal and checkpoint tests do not apply. The public API did not change.

## Acceptance criteria

| Criterion | Evidence | State |
| --- | --- | --- |
| V8: replacement order, convergence and limits match under forced spill | `SqlKeyedRecursionSpillTests` | Written and compiled, not run |
| V3: nullable and composite keys, skew, unmatched outer rows, cancellation | `SqlPackedJoinTests`, `SqlPackedJoinIndexTests` | Written and compiled, not run |
| V3: OPTIMIZER-08 returns 6 with one worker, several workers and forced spill | `SqlIntegerJoinTests` (existing), `SkewedTextKeysKeepMultiplicity` | Written and compiled, not run |
| V7: every matrix row is batched or has a tested fallback | `SqlVectorizedMatrixTests` for sources, types, expressions, files and other joins. The other rows cite existing suites | Written and compiled, not run |
| V7: DOUBLE results match the row engine | `DirectTablesStayBatched` in `SqlVectorizedMatrixTests`, and the comparison below | Comparison passed, tests not run |
| V7: allocations, peak bytes, spill and cancellation latency on both targets | [Measurements](#measurements) | Recorded |

Views, CTEs, derived tables, files, stored decimals, wide integers and linguistic collations are covered as tested fallbacks. They are not lowered to batches.

## Checks run

| Check | `net10.0` | `net11.0` |
| --- | --- | --- |
| `dotnet build ReactiveDB.slnx -c Release -warnaserror` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `scripts/TestPackageConsumer.cs` (packaged Native AOT) | Passed | Passed |
| `ReactiveDB.PerformanceGate`, default path | Passed after a retry | Passed after a retry |

In the first gate run, `ConcurrentPointReads` missed the time limit at one size on each target: 1,024 rows on `net10.0` and 16,384 rows on `net11.0`. This task did not change that path. Both sizes passed on both targets when measured again with long samples. Every other case passed the first time, and the largest allocation change was 0.05%.

The Native AOT sample now runs a spilled FULL key join, a spilled LEFT predicate join and a spilled `USING KEY` query, and compares each with the unlimited result (`samples/Smoke/PackedExecutionChecks.cs`).

A console comparison outside the repository ran the test queries and further shapes through the public API on `net10.0`, once without a budget and once with budgets from 4 KiB to 64 MiB. 154 of 155 comparisons returned the same rows, types and order. The remaining one used a 4 KiB budget, which is below the 8 KiB minimum for keyed state, and failed with an error naming `query_memory_bytes`. This does not replace the TUnit run.

## Measurements

Rows and values were identical at every budget and on both targets.

### Allocated bytes against the base revision

| Query | Default, base | Default, new | 64 MiB budget, base | 64 MiB budget, new | Change at 64 MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| Key join, INNER, 4,000 × 8,000 text keys | 3,775,440 | 3,775,552 | 5,268,360 | 5,400,672 | +2.5% |
| Key join, FULL | 3,979,136 | 3,979,248 | 5,836,480 | 5,968,792 | +2.3% |
| Predicate join, LEFT, 60 × 3,000 | 8,778,576 | 8,778,688 | 11,719,600 | 11,786,312 | +0.6% |
| `USING KEY`, 4,000 keys, 5 generations | 4,894,776 | 4,894,936 | 5,824,312 | 6,216,224 | +6.7% |
| `USING KEY` with `SUM`, 500 keys | 2,332,640 | 2,332,768 | 2,450,176 | 2,624,680 | +7.1% |

These are the `net10.0` figures. The `net11.0` percentages are the same to within 0.1 points. Nothing spills at 64 MiB.

### Time against the base revision

Median change over 80 interleaved samples per side, with tiered compilation off.

| Query | `net10.0` default | `net10.0` 64 MiB | `net11.0` default | `net11.0` 64 MiB |
| --- | ---: | ---: | ---: | ---: |
| Key join, INNER | -1.2% | +10.6% | -6.3% | +6.8% |
| Key join, FULL | -1.8% | +10.1% | -1.9% | +7.7% |
| Predicate join, LEFT | +1.5% | +1.3% | -1.0% | -0.7% |
| `USING KEY` | -8.4% | +11.8% | -6.1% | +4.2% |
| `USING KEY` with `SUM` | -3.7% | -10.5% | +5.8% | +3.1% |

### Forced spill

The figures in this section and the next were taken just before the last edit, which removed one hash lookup per new key in memory. The gate ran before that edit too. The build, the Native AOT check, the comparison and the two tables above use the final source.

| Query | Budget | Time, `net10.0` | Time, `net11.0` | Allocated, `net10.0` | Peak reserved | Spill written |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Key join, INNER | 1 MiB | 861 ms | 1,010 ms | 81.4 MB | 657,264 | 3,094,800 |
| Key join, INNER | 64 KiB | 1,514 ms | 1,543 ms | 85.4 MB | 42,508 | 4,911,391 |
| Key join, FULL | 1 MiB | 652 ms | 634 ms | 90.2 MB | 764,625 | 3,450,712 |
| Key join, FULL | 64 KiB | 1,815 ms | 1,822 ms | 99.4 MB | 51,129 | 5,621,107 |
| Predicate join, LEFT | 1 MiB | 427 ms | 419 ms | 153.6 MB | 221,312 | 348,368 |
| Predicate join, LEFT | 64 KiB | 450 ms | 460 ms | 158.7 MB | 13,952 | 354,024 |
| `USING KEY` | 1 MiB | 579 ms | 660 ms | 104.6 MB | 780,032 | 4,803,284 |
| `USING KEY` | 64 KiB | 4,335 ms | 4,209 ms | 396.7 MB | 50,048 | 21,669,158 |
| `USING KEY` with `SUM` | 1 MiB | 201 ms | 188 ms | 25.6 MB | 779,776 | 1,098,888 |
| `USING KEY` with `SUM` | 64 KiB | 1,336 ms | 1,369 ms | 83.2 MB | 50,336 | 5,733,584 |
| DOUBLE grouped reductions, 20,000 rows | 1 MiB | 157 ms | 142 ms | 21.2 MB | 763,072 | 1,113,144 |
| DOUBLE `ORDER BY`, 20,000 rows | 1 MiB | 684 ms | 651 ms | 120.7 MB | 526,952 | 9,627,024 |

Without a budget, the DOUBLE filter, grouping and sort stay batched and allocate the same as the base revision. With a finite budget, DOUBLE grouping and full sorts use the existing row operators that can spill.

### Cancellation latency

Time from `Cancel` to the end of the enumeration at a 1 MiB budget. Each query was cancelled at 20 points spread over its run. Attempts that finished first are left out.

| Query | `net10.0` median | `net10.0` max | `net11.0` median | `net11.0` max |
| --- | ---: | ---: | ---: | ---: |
| Key join, INNER | 2.4 ms | 12.6 ms | 2.0 ms | 12.2 ms |
| Key join, FULL | 2.1 ms | 3.9 ms | 1.9 ms | 25.7 ms |
| Predicate join, LEFT | 1.4 ms | 2.8 ms | 1.5 ms | 19.8 ms |
| `USING KEY` | 3.4 ms | 4.1 ms | 3.5 ms | 4.8 ms |
| `USING KEY` with `SUM` | 3.3 ms | 7.7 ms | 2.9 ms | 3.9 ms |
| DOUBLE filter | 0.2 ms | 1.1 ms | 0.2 ms | 0.4 ms |
| DOUBLE grouped reductions | 2.2 ms | 31.2 ms | 2.3 ms | 2.8 ms |
| DOUBLE `ORDER BY` | 2.5 ms | 3.0 ms | 2.5 ms | 3.1 ms |

In earlier runs on `net10.0`, the DOUBLE `ORDER BY` query twice had one slow cancellation, of 298 ms and 495 ms. The external sort did not change in this task, and the cause is unknown.

## Checks not run

1. **The TUnit suite and coverage on both targets.** The assignment allows only Mtpunittestmcp for test runs, and that server was not connected. Test counts, pass results and the 100% line and branch requirement are all unverified. Run the two commands in rule 5 of [NodeTasks.md](NodeTasks.md).
2. **Linux and macOS.** Only Windows x64 was available.
3. **Controlled hardware.** The machine was shared with other work, so single timings vary by up to 2 times.

## Gaps and decisions needed

1. **Time and memory limits when a join newly spills.** Joins and keyed recursion used to ignore `query_memory_bytes`. An input larger than its share now goes to disk and is much slower. For example, the FULL join at 1 MiB takes 652 ms, against 74 to 96 ms on the base revision. That is the purpose of the setting, but it is over the 15% and 10% limits in rule 7. The maintainer needs to accept this.
2. **Small budgets can now fail.** A join or keyed query that used to run unaccounted can raise an error naming `query_memory_bytes`. Keyed state needs at least 8 KiB to spill, and wide rows need more. A chain of large joins shares one budget.
3. **Values that cannot spill.** Maps, variants, tagged unions, tuples and application values work while the input fits in memory. They fail with an error once it has to spill.
4. **Predicate joins reread the right input for each left row.** `ON a.x = b.x AND a.y = b.y` takes this path. `USING (x, y)` and NATURAL joins use the key operator.
5. **Not charged to the budget:** LATERAL, ASOF and POSITIONAL joins, and keyed recursion with reductions that keep their inputs.
6. **Sources and types still on the row engine:** files, views, CTEs, derived tables, stored DECIMAL, HUGEINT, UBIGINT and linguistic collations. V7 accepts a tested fallback for these.

## Text for the shared inventories

The coordinator owns these files. They were not edited.

### `docs/vectorized-execution.md`

Replace the row "Join (other keys, nested loop, lateral, ASOF, positional, outer)" with two rows:

> | Join, other equality keys and conditions | Row operators over a build input that is charged to the budget. A larger build moves to packed, checksummed blocks, clustered by key hash for equality keys and replayed for other conditions | Row engine (`SqlIndexedJoin`, `SqlPredicateJoin`) | INNER, LEFT, RIGHT, FULL, SEMI and ANTI with a finite `query_memory_bytes`. `EXPLAIN` reports `packed key join` or `packed predicate join` | `SqlPackedJoinTests`, `SqlPackedJoinIndexTests`, `JoinTests`, `JoinOuterTests` | `EarlyExitReleasesTheJoin`, `EitherTokenCancelsTheJoin` | [R18 qualification](readiness-audit/R18-qualification.md#measurements) |
>
> | Join, lateral, ASOF and positional | None | Row engine (`SqlAsOfJoin`, `SqlJoinChain`) | Reports `join = row` | `SqlVectorizedMatrixTests`, `SqlJoinChainTests` | `JoinCancellationTests` | `JoinBenchmarks` |

In the row "Recursive CTEs":

- Batch path: "Packed generation batches for UNION and UNION ALL, including mutual recursion and `USING KEY`. Distinct history, keyed state and replay can spill".
- Scalar reference: "Row engine for unlimited recursion and for `USING KEY` reductions that keep their inputs".
- Equivalence evidence: add `SqlKeyedRecursionSpillTests`.

In the row "Scan: CSV, JSON, Parquet", add `SqlVectorizedMatrixTests` to the equivalence evidence.

In "Not lowered":

- Item 1: "Windows, set operations and recursion outside their bounded paths, and joins without a finite byte budget."
- Item 4: add "`SqlVectorizedMatrixTests` checks these fallbacks against direct-table results and `EXPLAIN`."

### `docs/readiness-audit/NodeTasks.md`

V8 and V7 are implemented. Keep both open until the TUnit suite passes with 100% coverage on both targets.

### `docs/ProductionReadiness.md`

> R18 joins and `USING KEY` recursion now respect `query_memory_bytes` and spill to disk. See the [R18 qualification report](readiness-audit/R18-qualification.md). R18 stays open until the test and coverage runs are complete.
