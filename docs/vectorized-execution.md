# Vectorized execution inventory (R18)

This page records which execution operators in the query scope have a batch or vectorized path, the scalar reference each path is checked against, and the evidence for result equivalence, cancellation and allocation behavior. It tracks production-readiness blocker R18 ([#335](https://github.com/ChrisPulman/ReactiveDB/issues/335)) and the vector batch requirements of TechnicalSpecification.md chapter 16.6, OPTIMIZER-07 and OPTIMIZER-13.

## Status in one paragraph

The SQL engine executes queries one row at a time over `IAsyncEnumerable<T>` pipelines (`SqlExtensions`, `SqlAggregate`, `SqlJoinChain`, `SqlOrder`, `SqlWindow`, `SqlSet` and related files). That row engine is the scalar reference for every SQL operator. There is now a batch layer with flat, constant, dictionary and arithmetic-sequence column encodings, validity bitsets and selection vectors that may repeat indices. It has scalar and vectorized kernels for comparison filters and for SUM/COUNT/MIN/MAX/AVG over nullable 64-bit integers and doubles, including grouped integer aggregation. The batch kernels are proven equivalent to their scalar reference, observe cancellation at batch and chunk boundaries, and do not allocate on prepared inputs. **The SQL planner does not lower queries onto the batch layer yet.** Joins, sorts, top-N, limit/offset, distinct, windows and set operations have no batch path. R18 therefore stays open (see [What remains](#what-remains)).

## Batch representation

| Type | Purpose |
| --- | --- |
| `VectorColumn<T>` (`src/ReactiveDB/VectorColumn.cs`) | Borrowed typed column. It has an encoding, flat values or dictionary entries, per-row dictionary codes, an optional per-row validity bitset, a constant value or sequence start, and a sequence step. |
| `VectorColumns` (`src/ReactiveDB/VectorColumns.cs`) | Validating factories: `Flat`, `Constant` (value or all-null), `Dictionary` (codes of null rows are ignored, per spec 16.6), and `Sequence` (checked last term). |
| `VectorEncoding` | `Flat`, `Constant`, `Dictionary`, `Sequence`. |
| `VectorBatch<T>` (`src/ReactiveDB/VectorBatch.cs`) | A column plus an optional selection vector of physical indices in logical order. Repeated indices are repeated logical rows. An empty selection selects nothing, and `default` is an empty batch. `TryRead` is the shared logical interface. |
| `VectorExecution` | `Scalar` reads one logical row at a time through `TryRead`. `Vector` uses the encoding-aware and SIMD kernels. Both live in the library, so the reference mode stays available for differential testing (spec 18 roadmap step 4). |

Element types are `long` and `double`. `IVectorKernel<T>` dispatches the typed kernels statically (`Int64VectorKernel`, `DoubleVectorKernel`). There is no reflection or runtime code generation, so the kernels are Native AOT safe on `net10.0` and `net11.0`. The kernels use `System.Numerics.Vector<T>` with scalar tails. They do not branch on `Vector.IsHardwareAccelerated`, so the same code runs on every vector width. The tests cover the width-dependent branches with lengths of 0, 1, 2, `Vector<long>.Count` ± 1, 2 × width + 1, 63/64/65, 255/256/257 (chunk), 2047/2048/2049 (default capacity) and odd remainders.

The existing public `int` batch APIs (`IntegerBatch`, `IntegerBatchReductionExtensions`, `NullableIntegerBatchReductionExtensions`, `BatchedBetweenExtensions`) are unchanged. The new layer is internal, so the public API baseline is unchanged.

## Operator inventory

The "SQL lowering" column says whether the SQL engine actually routes queries to the batch path today.

| Operator | Batch / vector path | Scalar reference | SQL lowering | Equivalence evidence | Cancellation evidence | Allocation evidence |
| --- | --- | --- | --- | --- | --- | --- |
| Scan: generated integer series `range`/`generate_series` | Block generation in `SqlSeries` (256-row blocks) | Row iteration of the same series | Yes | `SqlSeriesTests`, `SqlSeriesBetweenTests` | `SqlSeriesTests` (token per block) | `SeriesBenchmarks` |
| Scan: tables, CSV, JSON, Parquet | None (row materialization). Parquet decodes pages column-wise but emits rows | Row engine | n/a | Format-specific differential suites (`CsvDifferentialTests`, Parquet suites) | `SqlActiveScanCancellationTests`, `CsvCancellationTests` | Format benchmarks |
| Scan: batch encodings (flat, constant, dictionary, sequence, selection) | `VectorBatch<T>` and `VectorKernels.Gather` | `VectorBatch<T>.TryRead` | No | `VectorRepresentationTests`, `VectorFilterTests`, `VectorAggregateTests` | `VectorCancellationTests` | `VectorAllocationTests` |
| Filter: integer `BETWEEN` over series | SIMD compaction, `SqlSeries.Between.cs` | Row predicate | Yes, `col BETWEEN lit AND lit` over `range` | `SqlSeriesBetweenTests` | `SqlSeriesBetweenTests` | `SeriesBetweenBenchmarks` |
| Filter: `int` inclusive range over `ReadOnlyMemory<int>` batches | SIMD, `BatchedBetweenExtensions` (public) | Scalar predicate | No | `BatchedBetweenTests` | `BatchedBetweenTests` | `BatchedBetweenBenchmarks` |
| Filter: `=`, `<>`, `<`, `<=`, `>`, `>=` against a constant on nullable `long`/`double` | SIMD lane masks (`Int64VectorKernel.Compare`, `DoubleVectorKernel.Compare`). Constant columns are evaluated once. Dictionaries with up to 4096 entries are evaluated once per entry. Flat columns are compared in place. Selections and sequences are gathered into 256-row chunks | `VectorExecution.Scalar` (row-by-row `TryRead`) | No | `VectorFilterTests` (the scalar reference is also checked against `SqlComparison.Compare` for integers and exactly representable doubles) | `VectorCancellationTests` | `VectorAllocationTests` (zero bytes on prepared inputs) |
| Filter: general predicates (`AND`/`OR`, expressions, text, `IN`, `LIKE`, subqueries) | None | Row engine | n/a | Row engine suites | Row engine suites | n/a |
| Projection and scalar expressions | None | Row engine (`SqlExpression`, `SqlProjection`) | n/a | Row engine suites | Row engine suites | n/a |
| Aggregate: ungrouped `SUM/COUNT/MIN/MAX` over `int` batches | SIMD, `IntegerBatchReductionExtensions`, `NullableIntegerBatchReductionExtensions` (public) | Scalar loops in tests | No | `IntegerBatchReductionTests`, `NullableIntegerBatchTests` | Same | `IntegerBatchReductionBenchmarks`, `NullableIntegerBatchBenchmarks` |
| Aggregate: closed-form `SUM/COUNT/MIN/MAX/AVG` over a whole or `BETWEEN`-filtered series | Endpoint arithmetic, `SqlSeries.Reduction.cs` | Row aggregation | Yes | `SqlSeriesTests`, `SqlSeriesBetweenTests` | Same | `SeriesReductionBenchmarks` |
| Aggregate: ungrouped `SUM/COUNT/MIN/MAX/AVG` over nullable `long` | SIMD with exact 128-bit sums (signed high and unsigned low lane halves). Constant and unselected sequence columns use closed forms | `VectorExecution.Scalar` | No | `VectorAggregateTests` (also against an independent `Int128` reference), `VectorRepresentationTests` (OPTIMIZER-07) | `VectorCancellationTests` | `VectorAllocationTests`, `VectorAggregateBenchmarks` |
| Aggregate: ungrouped `SUM/COUNT/MIN/MAX/AVG` over nullable `double` | SIMD `COUNT/MIN/MAX` with NaN-last ordering. `SUM` keeps logical order, because floating-point addition is not associative | `VectorExecution.Scalar` | No | `VectorAggregateTests` (bit-exact sums, signed zeros and first-NaN payloads) | `VectorCancellationTests` | `VectorAllocationTests`, `VectorAggregateBenchmarks` |
| Aggregate: grouped `SUM/COUNT/MIN/MAX/AVG`, `long` key and value | `Int64GroupedAggregate`. Constant key batches reduce with the SIMD kernels. Dictionary keys with up to 4096 entries resolve once per entry. Other keys use per-row hashing without boxing | `VectorExecution.Scalar` | No | `VectorGroupedAggregateTests` (also against an independent first-appearance reference) | `VectorCancellationTests` | `VectorAllocationTests` (zero bytes once groups exist), `VectorGroupedAggregateBenchmarks` |
| Aggregate: all other functions, `DISTINCT`, `FILTER`, ordered aggregates, `HAVING`, grouping sets | None | Row engine (`SqlAggregate`, `SqlSum`, `SqlGrouping`) | n/a | Row engine suites | Row engine suites | n/a |
| Join (hash, nested loop, lateral, ASOF, positional, outer) | None | Row engine (`JoinExtensions`, `SqlJoinChain`, `SqlAsOfJoin`) | n/a | `JoinTests`, `JoinOuterTests`, `SqlJoinChainTests` | `JoinCancellationTests` | `JoinBenchmarks` |
| Sort and top-N | None | Row engine (`SqlOrder`, `SqlTopK`, `SqlGroupTopN`, bounded heap in `SqlExtensions`) | n/a | `SortKeyTests`, `GroupedTopNTests` | `GroupedTopNTests` | `OrderBenchmarks`, `GroupedTopNBenchmarks` |
| Limit / offset / fetch | None | Row engine (`OffsetExtensions`, `SqlOffsetParts`) | n/a | `OffsetTests`, `LimitAllTests`, `PercentLimitTests` | `PercentLimitTests` | `PercentLimitBenchmarks`, `FetchTiesBenchmarks` |
| Distinct | None | Row engine (`SqlDistinct`) | n/a | `DistinctResultTests`, `DistinctOnTests` | Row engine suites | `DistinctOnBenchmarks` |
| Window | None | Row engine (`SqlWindow*`) | n/a | `SqlWindow*Tests` | `WindowCancellationTests` | `WindowBenchmarks` |
| Set operations | None | Row engine (`SqlSet`, `SqlUnion`, `SqlSetPlan`) | n/a | `SetOuterTests`, `SetPromotionTests` | Row engine suites | `SetOuterBenchmarks` |
| Recursive CTEs | None | Row engine (`SqlRecursion`) | n/a | `RecursiveUnionTests`, `MutualRecursionTests` | `MutualRecursionTests` | `RecursionBenchmarks` |

## Semantics shared by both paths

- Nulls never match a comparison. Aggregates skip null rows. The storage bytes and dictionary codes of null rows are never read.
- Selections are applied before validity. Repeated selection indices count repeated rows in filters, sums, counts and groups. Filters return physical indices in logical order, so repeats survive.
- Integer sums are exact `Int128` values, so the kernels never overflow. Repeated `long.MaxValue` and `long.MinValue` inputs and constant columns of 2^31 − 1 rows are tested. Integer `AVG` converts the exact sum to `decimal` with a checked conversion, the same finalization the row engine's `SqlSum` uses. An out-of-range sum throws `OverflowException` on both paths, and a row count overflow is checked.
- Double ordering is SQL ordering: NaN sorts after every number and equals NaN, and `-0.0` equals `0.0`. `MIN`/`MAX` return the first equal extreme in logical order, so the sign of a zero and the payload of a NaN match the scalar path bit for bit. Double `SUM` accumulates in logical order on both paths, so results are bit-identical. The one exception is the payload of a NaN produced by arithmetic, which IEEE 754 leaves unspecified. Overflow to infinity is identical on both paths.
- The SQL row engine's `SUM` over `DOUBLE` accumulates in `decimal`. The double batch kernel accumulates in IEEE `double`, so it is not a drop-in replacement for the row engine's floating `SUM`. Lowering will need to choose one contract. The integer kernels and the row engine agree, and the OPTIMIZER-07 test checks both.

## OPTIMIZER-07

`VectorRepresentationTests` runs the row engine on `SELECT SUM(x),COUNT(x) FROM (VALUES (1),(NULL),(3)) t(x)` and gets `(4,2)`. It then encodes the same column at capacities 1, 2 and 2048 as flat, constant and dictionary batches. The constant encoding uses one constant batch per run. Every combination returns `(4,2)` for `long` and `double` on both paths, after a pass-through filter as well. Selecting every row twice returns `(8,4)`.

## Cancellation (OPTIMIZER-13 at the batch layer)

Every operator checks the token before each batch, and inside a batch before every 256-row chunk (`VectorKernels.ChunkLength`). Closed-form paths check once. Both paths check, so the work between checks is bounded by one chunk. `VectorCancellationTests` covers these cases:

- A pre-canceled token throws `OperationCanceledException` from every filter, reduction and grouped path, in every encoding and both modes.
- A stream that cancels the statement token when its third batch arrives stops at that batch boundary. No further input is pulled, for `AggregateAsync` and `Where` on both element types and both modes.
- A canceled consumer token linked through `GetAsyncEnumerator` throws.
- Early disposal releases the source without draining it.

Cancellation during sort and spill merge (the rest of OPTIMIZER-13) belongs to the row engine, which has no batch sort.

## Allocation

`VectorAllocationTests` measures `GC.GetAllocatedBytesForCurrentThread`:

- **Kernels:** zero bytes for every filter, integer and double reduction and grouped-aggregation path, in every generated encoding, at 2048 rows, in both modes. Scratch space is `stackalloc` with constant bounds.
- **Stream aggregation:** at most 4 KiB per statement over 100 batches of 2048 rows, independent of row count.
- **Stream filtering:** one owned selection array per batch, proportional to its logical row count. Pooled buffers are never handed to consumers (spec 16.6).

BenchmarkDotNet suites with `[MemoryDiagnoser]` compare `Scalar` (baseline) against `Vector` for 2048 and 65 536 rows across the flat, masked, dictionary, selection and constant shapes:

- `benchmarks/ReactiveDB.Benchmarks/VectorFilterBenchmarks.cs`
- `benchmarks/ReactiveDB.Benchmarks/VectorAggregateBenchmarks.cs`
- `benchmarks/ReactiveDB.Benchmarks/VectorGroupedAggregateBenchmarks.cs`

Shared inputs are in `VectorBenchmarkInputs.cs`.

### Local measurements

These numbers come from one BenchmarkDotNet `ShortRun`-style pass (`--job short --warmupCount 2 --iterationCount 5`) on 2026-12-19. The machine was a 12th Gen Intel Core i7-12650H with AVX2 and `Vector<T>` at 256 bits, running Windows 11, .NET 10.0.14, managed Release (not Native AOT). Other agents were building and testing on the same machine during the run, so absolute times are inflated and noisy. Treat the ratios as indicative, not as baselines. Each cell is the mean for 65 536 physical rows, scalar → vector. Every kernel benchmark reported zero allocated bytes on both paths.

| Shape | Integer reduce (µs) | Double reduce (µs) | Integer filter (µs) | Double filter (µs) |
| --- | --- | --- | --- | --- |
| flat | 764 → 195 | 1 070 → 384 | 480 → 323 | 554 → 333 |
| masked (1 null in 8) | 856 → 145 | 1 161 → 193 | 664 → 322 | 737 → 337 |
| constant | 657 → 0.013 (closed form) | 1 052 → 922 (ordered sum) | 471 → 123 (all rows selected) | 428 → 0.008 (no rows selected) |
| dictionary (16 entries) | 956 → 1 020 | 1 452 → 1 026 | 817 → 497 | 856 → 491 |
| selection (every row twice) | 1 892 → 1 931 | 2 719 → 2 070 | 1 667 → 2 240 | 1 721 → 2 359 |

Grouped integer aggregation over 65 536 rows took 2 028 → 146 µs for constant keys, 2 298 → 1 268 µs for dictionary keys and 2 092 → 1 629 µs for flat keys. Each grouped benchmark allocated the same 1.2–2.3 KB on both paths, because every invocation builds a fresh group table.

What this shows:

- Unselected flat and masked columns get a 3–6× speedup for reductions and about 1.5–2× for filters. Filter output emits one index per selected row, which bounds the gain.
- Constant columns reduce in constant time for integers.
- Dictionary filters gain from evaluating each entry once.
- Gathered paths are no faster than the scalar reference. This covers selections, dictionary reductions and sequences under a selection, where the 256-row gather dominates. Filtering a selected batch is about 1.3–1.4× slower than the scalar path. Gather-free selection kernels and dictionary-histogram reductions are follow-up work.

## What remains

R18 requires the execution operators for the full query scope. That is not met yet:

1. **Planner lowering.** The SQL engine does not build `VectorBatch<T>` inputs or call the batch kernels, except the pre-existing series `BETWEEN` and closed-form series reductions. Table, CSV, JSON and Parquet scans still materialize rows. Lowering needs typed column extraction from scans, a batch-to-row boundary that materializes stable values (spec 16.6), and a decision on the floating `SUM` contract described above.
2. **Operators without a batch path:** general and compound predicates, projections and scalar expressions, text/decimal/temporal/nested types, joins, sort and top-N, limit/offset, distinct, windows, set operations, recursion, and aggregates other than `SUM/COUNT/MIN/MAX/AVG`.
3. **Spill and parallel execution** for batch operators (OPTIMIZER-08, OPTIMIZER-11, and the sort and spill-merge part of OPTIMIZER-13).
4. **Gathered-path performance.** Selection and dictionary reductions go through a 256-row gather and are not faster than the scalar reference. Selected filters are slower. Gather-free selection kernels and dictionary-histogram reductions are needed before lowering selected batches.
5. **Controlled-hardware baselines.** The measurements above come from a shared developer machine. Threshold gates need repeated runs on controlled hardware with Native AOT and managed baselines per target framework (spec 16.10).
