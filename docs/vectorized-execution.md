# Vectorized execution (R18)

This page records SQL binder eligibility, physical batch operators, row fallbacks, and the tests for R18 ([#335](https://github.com/ChrisPulman/ReactiveDB/issues/335)). V1 covers OPTIMIZER-07, 15, 16 and 17 in [TechnicalSpecification.md](../TechnicalSpecification.md). Chapter 16 acceptance IDs are mapped below. V1–V8 are implemented in [PR #809](https://github.com/ChrisPulman/ReactiveDB/pull/809). The local qualification passed 26,717 library tests on each target with 100% line and branch coverage, and all 22 performance cases passed after recheck. All 12 CI lanes and the performance comparison passed for `6da1fa54` in [run 52507338115](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52507338115). F1 tracks cross-platform qualification of the integrated release revision.

## Status in one paragraph

The row engine executes SQL over `IAsyncEnumerable<T>` and serves as the SQL reference. The batch layer supports flat, constant, dictionary and arithmetic-sequence encodings, validity masks and repeated selection indices. Eligible direct-table queries can lower scans, filters, projections, grouping, reductions, DISTINCT and ordering to batch operators. Scalar batch mode and vector mode use the same bound plan. Some stages, including SQL DOUBLE accumulation and sort comparisons, use shared scalar logic in both modes. `EXPLAIN` reports the bound stages and `EXPLAIN ANALYZE` counts the batches processed.

## Batch representation

| Type | Purpose |
| --- | --- |
| `VectorColumn<T>` (`src/ReactiveDB/VectorColumn.cs`) | Borrowed typed column. It has an encoding, flat values or dictionary entries, per-row dictionary codes, an optional per-row validity bitset, a constant value or sequence start, and a sequence step. |
| `VectorColumns` (`src/ReactiveDB/VectorColumns.cs`) | Validating factories: `Flat`, `Constant` (value or all-null), `Dictionary` (codes of null rows are ignored, per spec 16.6), and `Sequence` (checked last term). |
| `VectorEncoding` | `Flat`, `Constant`, `Dictionary`, `Sequence`. |
| `VectorBatch<T>` (`src/ReactiveDB/VectorBatch.cs`) | A column plus an optional selection vector of physical indices in logical order. Repeated indices are repeated logical rows. An empty selection selects nothing, and `default` is an empty batch. `TryRead` is the shared logical interface. |
| `VectorExecution` | `Scalar` reads one logical row at a time through `TryRead`. `Vector` uses the encoding-aware and SIMD kernels. Both live in the library, so the reference mode stays available for differential testing (spec 18 roadmap step 4). |

Element types are `long` and `double`. `IVectorKernel<T>` dispatches the typed kernels statically (`Int64VectorKernel`, `DoubleVectorKernel`). There is no reflection or runtime code generation, so the kernels are Native AOT safe on `net10.0` and `net11.0`. The kernels use `System.Numerics.Vector<T>` with scalar tails. They do not branch on `Vector.IsHardwareAccelerated`, so the same code runs on every vector width. The tests cover the width-dependent branches with lengths of 0, 1, 2, `Vector<long>.Count` ± 1, 2 × width + 1, 63/64/65, 255/256/257 (chunk), 2047/2048/2049 (default capacity) and odd remainders.

In the operator matrix and SQL lowering rules, an integer lane accepts [signed 8–64-bit or unsigned 8–32-bit storage](SqlVectorizedScans.md#integer-storage). Every value in those domains fits in a signed 64-bit lane.

The existing public `int` batch APIs (`IntegerBatch`, `IntegerBatchReductionExtensions`, `NullableIntegerBatchReductionExtensions`, `BatchedBetweenExtensions`) are unchanged. The new layer is internal, so the public API baseline is unchanged.

## Operator inventory

The "SQL lowering" column says whether the SQL engine actually routes queries to the batch path today.

| Operator | Batch / vector path | Scalar reference | SQL lowering | Equivalence evidence | Cancellation evidence | Allocation evidence |
| --- | --- | --- | --- | --- | --- | --- |
| Scan: generated integer series `range`/`generate_series` | Block generation in `SqlSeries` (256-row blocks) | Row iteration of the same series | Series optimization, `vectorized = none` for the direct-table binder | `SqlSeriesTests`, `SqlSeriesBetweenTests` | `SqlSeriesTests` (token per block) | `SeriesBenchmarks` |
| Scan: SQL tables | `SqlVectorizedScan` reads up to 2048 records at a time into typed lanes and keeps source records for projection | Row engine | Direct tables with eligible predicates, projections, ordering, grouping or reductions | `SqlVectorizedEquivalenceTests`, `SqlTemporalOrderingTests` | `SqlVectorizedExecutionTests` | `SqlVectorizedExecutionTests`, `SqlVectorizedBenchmarks` |
| Scan: CSV, JSON, Parquet | None (row materialization). Parquet decodes pages column-wise but emits rows | Row engine | n/a | `SqlVectorizedMatrixTests`, `CsvDifferentialTests` and the Parquet differential suites | `SqlActiveScanCancellationTests`, `CsvCancellationTests` | Format benchmarks |
| Scan: batch encodings (flat, constant, dictionary, sequence, selection) | `VectorBatch<T>` and `VectorKernels.Gather` | `VectorBatch<T>.TryRead` | No | `VectorRepresentationTests`, `VectorFilterTests`, `VectorAggregateTests` | `VectorCancellationTests` | `VectorAllocationTests` |
| Filter: integer `BETWEEN` over series | SIMD compaction, `SqlSeries.Between.cs` | Row predicate | Series optimization, `vectorized = none` for the direct-table binder | `SqlSeriesBetweenTests` | `SqlSeriesBetweenTests` | `SeriesBetweenBenchmarks` |
| Filter: `int` inclusive range over `ReadOnlyMemory<int>` batches | SIMD, `BatchedBetweenExtensions` (public) | Scalar predicate | No | `BatchedBetweenTests` | `BatchedBetweenTests` | `BatchedBetweenBenchmarks` |
| Filter: `=`, `<>`, `<`, `<=`, `>`, `>=` against a constant on nullable `long`/`double` | SIMD lane masks (`Int64VectorKernel.Compare`, `DoubleVectorKernel.Compare`). Constant columns are evaluated once. Dictionaries with up to 4096 entries are evaluated once per entry. Flat columns are compared in place. Selections and sequences are gathered into 256-row chunks | `VectorExecution.Scalar` (row-by-row `TryRead`) | integer and DOUBLE columns under supported scans and aggregates. `AND`, `OR`, `NOT`, `BETWEEN`, `NOT BETWEEN` and parentheses combine predicates (`SqlVectorizedPredicate`) | `VectorFilterTests` (the scalar reference is also checked against `SqlComparison.Compare` for integers and exactly representable doubles) | `VectorCancellationTests` | `VectorAllocationTests` (zero bytes on prepared inputs) |
| Binary text equality, ordering and ranges | Batch selection on nullable text lanes | Row engine | Yes, direct column and string literal | `SqlVectorizedTextTests`, `SqlVectorizedOrderedTextTests` | `SqlVectorizedSelectTests` | `SqlVectorizedTextComparisonBenchmarks`, `SqlVectorizedTelemetryBenchmarks` |
| Filter: typed literal `IN` and `NOT IN` | Typed membership sets with SQL null semantics | Row engine | Direct integer, DOUBLE, Boolean, binary text, DATE and unzoned TIMESTAMP columns, plus supported numeric expressions | `SqlVectorizedIntegerMembershipTests`, `SqlVectorizedDoubleMembershipTests`, `SqlVectorizedTextMembershipTests`, `SqlTemporalFilterTests`, `SqlArithmeticMembershipTests` | Scan cancellation checks | n/a |
| Boolean predicates and reductions | Integral lanes with separate validity and Boolean result conversion | Row engine | Bare Boolean predicates and supported comparisons, truth tests, ranges and membership. Global and grouped reductions allow `COUNT`, `COUNT(DISTINCT ...)`, `MIN`, `MAX`, `BOOL_AND`, `BOOL_OR`, `SUM` and `AVG` | `BooleanPredicateTests`, `BooleanReductionTests`, `BooleanFilterAggregateTests` | Scan cancellation checks | `BooleanVectorBenchmarks` |
| Filter: temporal comparison, range and identity | Typed DATE and TIMESTAMP lanes with validity | Row engine | Typed literals and supported same-domain column comparisons. Mixed DATE/TIMESTAMP predicates fall back | `SqlTemporalFilterTests` | Scan cancellation checks | n/a |
| Literal LIKE, ILIKE, GLOB and standalone SIMILAR TO | Bound pattern over nullable text lanes | Row engine | Direct binary text columns | `SqlVectorizedLikeTests`, `SqlVectorizedILikeTests`, `SqlVectorizedGlobTests`, `SqlVectorizedSimilarTests` | `SqlPatternSelectionTests` | `SqlPatternBenchmarks` |
| Ordinal text functions and measurements | Nullable text selection with ordinal matching and scalar SQL measurements | Row engine | Supported direct text columns and literal or direct-column operands in `WHERE` and aggregate `FILTER` | `VectorTextAffixLiteralTests`, `VectorTextColumnsTests`, `VectorTextPositionTests`, `VectorTextCharacterLengthTests`, `VectorTextEncodedLengthTests` | Scan cancellation checks | n/a |
| IS DISTINCT FROM and IS NOT DISTINCT FROM | Comparison and validity selections | Row engine | Direct integral, DOUBLE and binary text columns versus a literal | `SqlVectorizedIntegerIdentityTests`, `SqlVectorizedDoubleIdentityTests`, `SqlVectorizedTextIdentityTests` | Scan cancellation tests | `SqlIdentityBenchmarks` |
| Filter: other predicates (unsupported expressions, linguistic text comparisons, dynamic patterns, compound regular expressions, subqueries) | None | Row engine | n/a | Row engine suites | Row engine suites | n/a |
| Direct column projection | Typed scan with optional predicate and page | Row engine | Yes | `SqlVectorizedSelectTests` | `SqlVectorizedSelectTests` | `SqlVectorizedScanBenchmarks` |
| Computed numeric projection | Direct-table scan with checked integer and DOUBLE arithmetic, including lane-specific `//` quotient and `%` remainder, optional predicate, ordering and page | Row engine | Yes, for supported expressions in every ordering-key position | `SqlComputedKernelTests`, `SqlComputedArithmeticTests` | Scan cancellation checks | `SqlComputedBenchmarks`, `SqlIntegerBatchBenchmarks` |
| Computed fixed-point projection and keys | Exact coefficients with bounded intermediate precision | Row engine | Supported integer and decimal-literal arithmetic for projection, ordering and output distinct. Stored DECIMAL operands, unsupported precision and casts fall back | `SqlDecimalBatchOrderTests` | Scan cancellation checks | `SqlComputedBenchmarks` |
| Computed numeric predicate | Typed arithmetic steps and nullable comparison selections | Row engine | Supported arithmetic in `WHERE` and aggregate `FILTER` on direct SQL tables | `SqlArithmeticMembershipTests`, `SqlArithmeticFilterTests`, `SqlArithmeticOverflowTests`, `SqlArithmeticFallbackTests` | `SqlArithmeticCancellationTests` | n/a |
| Computed numeric aggregate input and grouping key | Arithmetic batch steps feed reduction and grouping slots | Row engine | Supported arithmetic in `COUNT`, `SUM`, `AVG`, `MIN`, `MAX`, `COUNT(DISTINCT ...)` and grouping keys | Computed reduction differential tests | Scan cancellation checks | n/a |
| [Weighted averages](WeightedAverage.md) | Compensated sums in selected row order | Row engine | Grouped and global numeric values and weights, arithmetic inputs, WHERE and FILTER | SqlWeightedBatchTests, WeightedAverageTests | Chunk and batch checks | SqlWeightedBatchBenchmarks |
| [Integer moments and regression](IntegerStatistics.md) | Dense and selected scalar batch kernels with exact integer totals | Independent scalar reference | Grouped and global signed and unsigned 8–32 bit columns and supported arithmetic expressions, including WHERE and FILTER | IntegerStatisticsDifferentialTests, SqlIntegerStatisticsRegressionTests, SqlIntegerStatisticsGroupedTests, SqlIntegerStatisticsUnsignedTests, SqlIntegerStatisticsComputedTests, SqlIntegerStatisticsFiltersTests | Dense blocks and sparse lanes | IntegerStatisticsBenchmarks, SqlIntegerStatisticsBenchmarks |
| Aggregate: ungrouped `SUM/COUNT/MIN/MAX` over `int` batches | SIMD, `IntegerBatchReductionExtensions`, `NullableIntegerBatchReductionExtensions` (public) | Scalar loops in tests | No | `IntegerBatchReductionTests`, `NullableIntegerBatchTests` | Same | `IntegerBatchReductionBenchmarks`, `NullableIntegerBatchBenchmarks` |
| Aggregate: closed-form `SUM/COUNT/MIN/MAX/AVG` over a whole or `BETWEEN`-filtered series | Endpoint arithmetic, `SqlSeries.Reduction.cs` | Row aggregation | Series optimization, `vectorized = none` for the direct-table binder | `SqlSeriesTests`, `SqlSeriesBetweenTests` | Same | `SeriesReductionBenchmarks` |
| Aggregate: ungrouped `SUM/COUNT/MIN/MAX/AVG` over nullable `long` | SIMD with exact 128-bit sums (signed high and unsigned low lane halves). Constant and unselected sequence columns use closed forms | `VectorExecution.Scalar` | Yes, integer columns, and `COUNT(*)` | `VectorAggregateTests` (also against an independent `Int128` reference), `VectorRepresentationTests` (OPTIMIZER-07) | `VectorCancellationTests` | `VectorAllocationTests`, `VectorAggregateBenchmarks` |
| Aggregate: ungrouped `SUM/COUNT/MIN/MAX/AVG` over nullable `double` | SIMD `COUNT/MIN/MAX` with NaN-last ordering. `SUM` keeps logical order, because floating-point addition is not associative | `VectorExecution.Scalar` | `COUNT` uses the kernel. `SUM`/`AVG` use the SQL accumulator. Supported `MIN`/`MAX` preserve SQL comparison and first-tie behavior | `VectorAggregateTests` (bit-exact sums, signed zeros and first-NaN payloads) | `VectorCancellationTests` | `VectorAllocationTests`, `VectorAggregateBenchmarks` |
| Aggregate: grouped `SUM/COUNT/MIN/MAX/AVG`, `long` key and value | `Int64GroupedAggregate`. Constant key batches reduce with the SIMD kernels. Dictionary keys with up to 4096 entries resolve once per entry. Other keys use per-row hashing without boxing | `VectorExecution.Scalar` | Yes, one integer key, integer values and `COUNT(*)` | `VectorGroupedAggregateTests` (also against an independent first-appearance reference) | `VectorCancellationTests` | `VectorAllocationTests` (zero bytes once groups exist), `VectorGroupedAggregateBenchmarks` |
| Text and temporal COUNT, MIN, MAX and supported COUNT(DISTINCT) | Per-slot reductions and typed sets | Row engine | Global or grouped. Distinct counts accept integral, DOUBLE, binary text, DATE and unzoned TIMESTAMP inputs and supported numeric expressions | `SqlVectorizedTextReductionTests`, `SqlVectorizedTextDistinctTests`, `SqlTemporalReductionTests` | `SqlVectorizedExecutionTests` | `SqlVectorizedTelemetryBenchmarks` |
| Group keys | Typed tuple hashing and per-group reduction slots | Row engine | Mixed nullable direct integer, DOUBLE, Boolean, VARCHAR, TEXT, DATE and unzoned TIMESTAMP keys, plus supported computed integer/DOUBLE terms. With a finite byte budget, grouped reductions replay packed hash partitions, keep the input order in each group and publish groups in first-appearance order (`SqlGroupedAggregateSpillTests`) | `SqlVectorizedV1Tests`, `SqlVectorizedEquivalenceTests`, `SqlTemporalReductionTests` | `SqlVectorizedKeyCancellationTests` | `SqlGroupKeyBenchmarks` |
| Aggregate: all other functions, other `DISTINCT`, unsupported `FILTER` predicates, ordered aggregates, grouping sets, unsupported grouping keys | None | Row engine (`SqlAggregate`, `SqlSum`, `SqlGrouping`) | n/a | Row engine suites | Row engine suites | n/a |
| Join, one integer key | Batched integer build with bounded parallel partition finalization and packed, checksummed spill blocks | Row engine | Inner and left joins on one direct INTEGER or BIGINT equality key, with integer build payloads and a finite `query_memory_bytes` budget | `SqlIntegerJoinTests` covers OPTIMIZER-08, skew, null keys, duplicate order and unmatched left rows | `CancellationAfterPrefix`, `DistinctTokensCancelTheBoundJoin`, `DisposalReleasesPackedSpill` | `ReactiveDB.PerformanceGate` measures the default join path |
| Join, other equality keys and conditions | Row operators over a build input charged to the budget. A larger build moves to packed, checksummed blocks, clustered by key hash for equality keys and replayed for other conditions | Row engine (`SqlIndexedJoin`, `SqlPredicateJoin`) | INNER, LEFT, RIGHT, FULL, SEMI and ANTI with a finite `query_memory_bytes`. `EXPLAIN` reports `packed key join` or `packed predicate join` | `SqlPackedJoinTests`, `SqlPackedJoinIndexTests`, `JoinTests`, `JoinOuterTests` | `EarlyExitReleasesTheJoin`, `EitherTokenCancelsTheJoin` | [R18 measurements](readiness-audit/R18-qualification.md#measurements) |
| Join, lateral, ASOF and positional | None | Row engine (`SqlAsOfJoin`, `SqlJoinChain`) | Reports `join = row` | `SqlVectorizedMatrixTests`, `SqlJoinChainTests` | `JoinCancellationTests` | `JoinBenchmarks` |
| Direct-column ordering | Stable bounded heap or in-memory sort fed by typed scan batches. With a finite query byte budget, full sorts use an external merge in the row engine | Row engine | Mixed integer, DOUBLE, Boolean, binary text, DATE and unzoned TIMESTAMP keys with independent directions and null placement | `SqlVectorizedV1Tests`, `SqlVectorizedFullSortTests`, `SqlTemporalOrderingTests` | `SqlVectorizedSortCancellationTests` | `SqlVectorizedTopOrderBenchmarks`, `SqlVectorizedTelemetryBenchmarks` |
| Other sort and top-N | None | Row engine (`SqlOrder`, `SqlTopK`, `SqlGroupTopN`, bounded heap in `SqlExtensions`) | n/a | `SortKeyTests`, `GroupedTopNTests` | `GroupedTopNTests` | `OrderBenchmarks`, `GroupedTopNBenchmarks` |
| Limit / offset / fetch | Bounded direct scan pages, ordered heaps or sort followed by paging | Row engine (`OffsetExtensions`, `SqlOffsetParts`) | Batches when the underlying scan and order bind. Percent and tie semantics depend on the page shape below | `SqlVectorizedV1Tests`, `SqlVectorizedPercentOrderTests`, `SqlVectorizedTiesTests` | `PercentLimitTests` | `PercentLimitBenchmarks`, `FetchTiesBenchmarks` |
| DISTINCT and DISTINCT ON | Typed sets before projection or ordered peer selection | Row engine | Eligible unordered and ordered direct-table shapes with integral, DOUBLE, Boolean, binary text or temporal distinct keys. Ordered shapes also require eligible sort terms. With a finite byte budget, both forms use packed key partitions, and ordered queries sort externally before deduplication, pagination and boundary ties | `SqlIntegerDistinctIntegrationTests`, `SqlIntegerDistinctPageTests`, `SqlTemporalOrderingTests` | `IntegerSetDistinctCancellationTests` | `IntegerSetDistinctSqlBenchmarks`, `DistinctOnBenchmarks` |
| Window | Fixed nullable INTEGER ROWS frames under a finite byte budget. Other supported frames replay complete partitions from packed spill runs | Row engine (`SqlWindow*`) | Finite `query_memory_bytes`. `EXPLAIN` reports `window_execution` | `SqlWindow*Tests`, `SqlWindowSpillTests` | `WindowCancellationTests` | `WindowBenchmarks` |
| Set operations | [Nullable integer batches](IntegerBatchSets.md), all six forms | SQL uses batches for aligned INTEGER keys, with promotion to general comparison. A finite row cap selects row execution | Row inputs in SQL. `EXPLAIN` reports `set_execution`. With a finite byte budget, all forms except UNION ALL use packed key partitions and keep the row engine's order and duplicate counts (`SqlSetSpillTests`). UNION ALL streams | `IntegerSetDifferentialTests`, `IntegerSetWideDifferentialTests`, `IntegerSetPromotionTests`, `SqlIntegerSetIntegrationTests`, `SqlIntegerWideIntegrationTests` | `IntegerSetCancellationTests` | `IntegerSetBenchmarks`, `IntegerSetWideBenchmarks`, `IntegerSetSqlBenchmarks` |
| Recursive CTEs | Packed generation batches for UNION and UNION ALL, including mutual recursion and `USING KEY`. Distinct history, keyed state and replay can spill | Row engine (`SqlRecursion`) for unlimited recursion and `USING KEY` reductions that keep their inputs | Finite `query_memory_bytes`. `EXPLAIN` reports `recursion_execution` | `RecursiveUnionTests`, `MutualRecursionTests`, `SqlRecursionSpillTests`, `SqlKeyedRecursionSpillTests` | `MutualRecursionTests` | [R18 measurements](readiness-audit/R18-qualification.md#measurements) |

## Semantics shared by both paths

- Nulls never match a comparison. Aggregates skip null rows. The storage bytes and dictionary codes of null rows are never read.
- Selections are applied before validity. Repeated selection indices count repeated rows in filters, sums, counts and groups. Filters return physical indices in logical order, so repeats survive.
- Integer sums are exact `Int128` values, so the kernels never overflow. Repeated `long.MaxValue` and `long.MinValue` inputs and constant columns of 2^31 − 1 rows are tested. Integer `AVG` converts the exact sum to `decimal` with a checked conversion, the same finalization the row engine's `SqlSum` uses. An out-of-range sum throws `OverflowException` on both paths, and a row count overflow is checked.
- At the batch-kernel level, DOUBLE ordering places NaN after every number and treats NaNs and signed zeros as equal. `MIN`/`MAX` retain the first equal extreme in logical order. Kernel DOUBLE sums accumulate in logical order across scalar and vector modes, with the usual exception that an arithmetic NaN payload is unspecified.
- The low-level DOUBLE batch kernel sums and compares in floating point. SQL numeric reductions use the SQL accumulator described in [DOUBLE semantics](#double-semantics). OPTIMIZER-07 uses exactly representable values to compare the row reference with the integer and DOUBLE kernels.

## OPTIMIZER-07

`VectorRepresentationTests` runs the row engine on `SELECT SUM(x),COUNT(x) FROM (VALUES (1),(NULL),(3)) t(x)` and gets `(4,2)`. It then encodes the same column at capacities 1, 2 and 2048 as flat, constant and dictionary batches. The constant encoding uses one constant batch per run. Every combination returns `(4,2)` for `long` and `double` on both paths, after a pass-through filter as well. Selecting every row twice returns `(8,4)`.

## Cancellation (OPTIMIZER-13 at the batch layer)

Every operator checks the token before each batch, and inside a batch before every 256-row chunk (`VectorKernels.ChunkLength`). Closed-form paths check once. Both paths check, so the work between checks is bounded by one chunk. `VectorCancellationTests` covers these cases:

- A pre-canceled token throws `OperationCanceledException` from every filter, reduction and grouped path, in every encoding and both modes.
- A stream that cancels the statement token when its third batch arrives stops at that batch boundary. No further input is pulled, for `AggregateAsync` and `Where` on both element types and both modes.
- A canceled consumer token linked through `GetAsyncEnumerator` throws.
- Early disposal releases the source without draining it.

`SqlExternalSortTests` and `SqlExternalSortMergeTests` cover cancellation while sorted runs are written and merged.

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

## SQL lowering

`SqlExtensions` binds a SELECT over a SQL table (`SqlTable` passes its `SqlLayout`). [Direct column and computed numeric projections](SqlVectorizedScans.md) can filter and page batches; without ordering they preserve source order. When the query groups or aggregates, `SqlAggregate.Vectorize` builds a `SqlVectorizedPlan` if every part is supported:

- The source is a direct table scan, including multi-candidate index scans and sampling. Exact probes with at most one candidate avoid batch setup. Joins, derived tables, views, CTEs and other sources keep the row engine.
- `WHERE` is empty or consists of supported predicates, including comparisons (`=`, `<>`, `!=`, `<`, `<=`, `>`, `>=`) between an integer column and an integer literal in either order, supported computed numeric operands, `BETWEEN`, `NOT BETWEEN`, typed literal `IN` and `NOT IN`, `IS NULL`, `IS NOT NULL`, nested `NOT`, `AND`, `OR` and parentheses (at most 64 levels). [DOUBLE predicates](DoublePredicates.md) accept supported numeric literals with fractional parts or exponents. [Direct text filters](SqlVectorizedScans.md) support binary equality, ordered comparisons, ranges and quoted-string membership, as well as the documented ordinal text functions and measurements. SQL unknown remains unknown under negation, and a null member makes an unmatched membership result unknown.
- There is no `GROUP BY`, or grouping keys are direct integer, DOUBLE, Boolean, VARCHAR, TEXT, DATE or unzoned TIMESTAMP columns or supported computed numeric expressions. Supported keys may be mixed, repeated and nullable. Grouping sets and unsupported expression keys keep the row engine.
- Global and grouped plans accept `COUNT(*)` and `COUNT`, `SUM`, `AVG`, `MIN` and `MAX` over integer and DOUBLE columns or supported computed numeric inputs. Binary text and supported temporal columns allow `COUNT`, `MIN`, `MAX` and [distinct counts](vectorized-count-distinct.md). The inventory also lists Boolean, weighted and statistical reductions. Aggregate-local `FILTER` must bind to a supported predicate. The binder discards order-insensitive aggregate ordering after validating it. An explicit ordering that a reduction uses, such as `WEIGHTED_AVG` with `ORDER BY`, keeps row execution.

`HAVING`, expressions over aggregates, `ORDER BY`, `LIMIT`, `OFFSET` and `DISTINCT` on the output need no lowering: the plan returns the same key and aggregate slots as the row engine, and the existing output code projects them.

Execution (`SqlVectorizedPlan.ExecuteAsync`) reads the same record stream the row engine would, 2048 records at a time, into flat column batches with validity bitsets (`SqlVectorizedScan`). The filter produces an ascending selection. `AND` filters the left selection again, and `OR` merges two selections. Aggregate `FILTER` predicates select from that WHERE selection. Identical aggregate predicates share a per-batch selection mask, while each reduction applies its own filter. Groups form from WHERE-selected rows even when an aggregate receives no rows. `COUNT` returns `long`. Integral `SUM` and `AVG` convert the exact 128-bit sum to decimal at finalization. DOUBLE reductions follow the [SQL accumulator](#double-semantics), and extrema and direct keys keep the stored type. Null key components group together, and groups come out in first-appearance order, as on the row engine.

Computed grouping keys and unfiltered aggregate inputs are evaluated for rows
selected by `WHERE`. A filtered aggregate consumes lanes only for matching rows.
The arithmetic kernels record deferred overflow bits during batch evaluation.
A failure in a filtered-out argument is never raised. Supported repeated calculations can share batch steps.
The supported arithmetic and its 64-step budget follow the computed projection
rules. Supported computed numeric predicates also lower in `WHERE` and aggregate
`FILTER`. When batch arithmetic reports an error, the original predicate is
evaluated in selected row order, preserving short-circuit and error behavior.
Predicate arithmetic uses the existing `filter` and `aggregate filter` EXPLAIN
labels. Unsupported expression shapes or an exceeded budget retain row
execution. Supported ordinal text functions and measurements can also lower in
`WHERE` or aggregate `FILTER`; their argument and comparison constraints are
described in [vectorized scans](SqlVectorizedScans.md#ordinal-text-functions-in-filters).

### Ordering projections

Supported direct projections can order by multiple integer, DOUBLE, Boolean, VARCHAR, TEXT, DATE and unzoned TIMESTAMP columns, including mixed types. Each term retains its direction and null placement. Rows equal on every SQL ordering key are peers. Their input order is preserved, including when selecting a bounded page. Unsupported ordering terms fall back to the row engine.

Supported computed integer, DOUBLE and fixed-point expressions and projection aliases can appear in
every ordering-key position, including hidden expressions. They can be combined with
direct stored-column keys in full sorts, bounded top-N pages and WITH TIES.
Projected and ordering calculations share a 64-step budget. Unsupported expressions
and plans exceeding the budget retain the row engine. Retained computed values
use pooled storage. The eligible arithmetic and detailed ordering limits are in
[vectorized scans](SqlVectorizedScans.md).

Computed arithmetic includes `//` and `%` over integer and DOUBLE operands.
Integer division truncates toward zero. By default a zero integer divisor yields
SQL null. A DOUBLE operand selects floating-point division for `//`, preserving
fractional quotients, infinities and NaN. Remainders follow the dividend's sign.
The [arithmetic settings](SessionSettings.md#division-and-remainder) can bind `/`
as `//` or reject zero divisors. Batches keep the bound settings and defer the
error until the result is observed.
The same rules apply in projections, aliases and hidden ordering expressions
at every ordering position.

The batch engine evaluates integer quotient and remainder and DOUBLE remainder
one lane at a time. DOUBLE division uses SIMD when available in vector mode.
The validity bitmap tracks nulls and a separate error bitmap defers overflow
until a selected row or an ordering comparison needs that result.

A bounded, non-percent `LIMIT` or `FETCH` without `WITH TIES` uses a heap when `limit + offset` is less than `int.MaxValue`. EXPLAIN reports `top n`. Unbounded ordering, `WITH TIES`, and bounds where `limit + offset` is at least `int.MaxValue` use an in-memory sort, reported as `sort`. Ordered percentages strictly between 0% and 100% sort in memory before applying the percentage. A 0% limit exits without scanning and 100% uses the unbounded path. The full sort retains rows in memory and can therefore grow with the input. A finite `query_memory_bytes` makes a full `ORDER BY` or `WITH TIES` use a stable external merge instead, reported as `spill-capable`.

### DOUBLE semantics

SQL `SUM` and `AVG` add the [exact numbers](NumericKeys.md) of ordinary DOUBLE inputs as decimals in input order and preserve the result scale across batches. Finite inputs outside the decimal range, sufficiently small nonzero inputs and subtotals beyond that range accumulate in units of the smallest binary64 value and produce a DOUBLE result. NaN and infinities raise `OverflowException` when converted for accumulation. Count-only queries accept these inputs without conversion, and aggregate-local filters can exclude them from an accumulator.

The row engine gives each finite double one [exact number](NumericKeys.md) that is the same on every target. The next representable double above 1 is greater than 1 on .NET 10 and .NET 11. [DOUBLE filters](DoublePredicates.md) compare binary values after locating the literal between two doubles. [DOUBLE extrema](sql-double-extrema.md) retain the first of equal inputs, such as signed zeros.

### Cancellation and bounded work

The lowered plan consumes the same table enumerator, so the R10 scan yields (one thread-pool yield per 1024 records) and index candidate limits are unchanged. It checks the statement token after every record it reads, before each 256-row kernel chunk, and between completed groups. A token canceled while a batch is being filled stops the scan at that record, exactly as on the row engine. Scan buffers are bounded: one 2048-row buffer per referenced column, one selection and up to two scratch selections per `AND`/`OR`. Grouped state grows with the number of groups, and distinct state grows with value cardinality.

### Observability

Read the `explain_value` for `explain_key = 'vectorized'`. The binder emits stages in this order. Brackets mark optional stages, and the alternatives within parentheses depend on the bound plan.

| Bound path | `vectorized` value | Row fallback examples |
| --- | --- | --- |
| Direct or computed projection | `scan[, filter], (projection or computed projection)` | Unsupported computed projection, source or predicate |
| Ordered projection | `scan[, filter], (sort or top n), (projection or computed projection)` | Collated text or DECIMAL sort key, unsupported expression, or arithmetic beyond the step budget |
| Output DISTINCT and DISTINCT ON | `scan[, filter], distinct[, sort or top n], (projection or computed projection)` | Unsupported distinct key, projection or ordering term |
| Global reduction | `scan[, filter][, aggregate filter][, computed input], aggregate` | Unsupported input, aggregate signature, DISTINCT modifier or FILTER, or retained aggregate ordering |
| Parallel global reduction | `scan[, filter], parallel aggregate` | See [parallel reduction](#parallel-reduction) |
| Grouped reduction | `scan[, filter][, aggregate filter][, computed input], grouped aggregate` | Grouping sets and unsupported grouping expressions, collation, source or reduction |
| Row fallback | `none` | No bound vector plan. `EXPLAIN` provides the same fallback value for all of these cases |

For example, `scan, filter, aggregate filter, computed input, grouped aggregate` identifies an eligible grouped query with a statement filter, an aggregate-local filter and computed inputs. `EXPLAIN ANALYZE` adds `vectorized_batches` for a lowered plan, including `0` for empty input. The counter counts non-empty physical batches, including batches whose filter selects no rows.

### Parallel reduction

`SET aggregate_workers = 4` lets a global reduction use up to 16 workers. The default is 1, so ordinary queries keep the serial plan. One reader fills parts of up to 8192 records in scan order. Each worker filters and reduces its own part. After the last part, the engine merges the states of all workers, including the workers that had no input. An empty input therefore gives `COUNT(*) = 0` and `SUM(x) = NULL`.

The plan uses this path when all of these conditions are true:

- The query reads one SQL table and has no `GROUP BY`, `DISTINCT` aggregate, aggregate `FILTER` or computed input.
- Every result is `COUNT(*)`, or `COUNT`, `SUM`, `AVG`, `MIN` or `MAX` over an integer column. The order of the input cannot change these results. `DOUBLE` sums depend on the order.
- `query_memory_bytes` has no limit, because the budget does not cover the buffers of the workers.

Other queries keep one worker. `EXPLAIN` shows `parallel aggregate`, and `EXPLAIN ANALYZE` adds `aggregate_workers`, the number of merged states. A derived table, such as `(SELECT 1 AS x WHERE FALSE) t`, stays on the row engine.

### Differential evidence

| Criterion | Tests and observable results |
| --- | --- |
| OPTIMIZER-01 | `OptimizerConformanceTests.BindingPrecedesElimination` checks binding errors before elimination and explanation without evaluation. |
| OPTIMIZER-02 | `OptimizerConformanceTests.NullLogicSurvivesAccessPaths` compares indexed and unindexed NULL logic. |
| OPTIMIZER-03 | `OptimizerConformanceTests.OuterJoinPreservesNullExtension` checks outer rows and the post-join NULL filter. |
| OPTIMIZER-04 | `OptimizerConformanceTests.IndexResidualsRemainExact` checks results, candidates and retained residuals across access paths. |
| OPTIMIZER-05 | `OptimizerConformanceTests.TopNRespectsOffset` checks offset and zero source reads; `SqlExternalSortMergeTests.StablePagesMatchReference` checks external pages. |
| OPTIMIZER-06 | `OptimizerConformanceTests.StatisticsAlterEstimatesOnly` checks statistics publication, unchanged answers and canceled analysis. |
| OPTIMIZER-07 | `VectorRepresentationTests` checks the SQL row reference and scalar/vector kernels at capacities 1, 2 and 2048 across flat, constant and dictionary encodings. It checks NULL validity, filtering, repeated physical indices and invalid representations. |
| OPTIMIZER-08 | `SqlIntegerJoinTests.Optimizer08Multiplicity` returns six with one worker, multiple workers and forced spill; `ParallelBuildPreservesMultiplicity` covers skew. |
| OPTIMIZER-09 | `OptimizerConformanceTests.EmptyAggregateState` checks `(0,NULL)` for the derived table of the specification on the row engine. `SqlParallelAggregateTests.EmptyInputUsesTheParallelPath` checks `(0,NULL)` for an empty table and for filters that reject every row, with `parallel aggregate` in the plan and four merged worker states at run time. `ParallelEqualsSerial` compares both paths for 0 to 70,000 rows. |
| OPTIMIZER-10 | `OptimizerConformanceTests.RuntimeExplanationExecutesOnce` checks runtime source/output rows and their absence from ordinary explanation. `SqlExplainJsonTests` validates structured plans of representative queries against the [published schema](schemas/explain-v1.schema.json), and checks that `EXPLAIN (ANALYZE, FORMAT JSON)` reads its source once. |
| OPTIMIZER-11 | `SqlExternalSortTests.SeriesSpillsAndReturnsEveryRow`, `BudgetedSqlReleasesRunsOnEarlyDisposeAndQuotaFailure` and `CorruptFinalFrameReleasesAllResources` cover bounded output and cleanup. |
| OPTIMIZER-12 | `OptimizerConformanceTests.SnapshotCorrectnessSurvivesPlanReuse` compares the captured query with a later committed view. |
| OPTIMIZER-13 | `SqlExternalSortTests.SeriesCancellationReleasesSpillFiles` and `SqlExternalSortMergeTests.IntermediateMergeCancellationReleasesEveryRun` cover both tokens and merge cleanup. |
| OPTIMIZER-14 | `OptimizerEquivalenceCorpusTests.IndexedPlansMatchReference` compares seeded indexed and statistics-informed plans with an unindexed reference, including collations and correlated subqueries. `OptimizationMatchesReference` and the source tests in the same class run each [listed optimization](query-optimization.md#optimizations-in-the-corpus) and require proof that it was selected. `MismatchMessageReproducesTheFailure` checks that a failure contains the seed, both statements and both structured plans. |
| OPTIMIZER-15 | `SqlVectorizedV1Tests.NullableTuplesKeepCountsAndDistinctValues` asserts the specification's four typed groups and the empty result. `MixedGroupReductionsRetainTheFilteredTail` uses BIGINT, VARCHAR and INTEGER keys with a repeated key term and selects one row from each of two full batches and a one-row tail. `SqlVectorizedGroupPairsTests`, `SqlVectorizedWideKeysTests`, `SqlVectorizedMixedKeysTests` and `SqlVectorizedEmptyKeysTests` cover reordered, wider and all-null keys and an empty selection. |
| OPTIMIZER-16 | `SqlVectorizedV1Tests` compares mixed-key integral, text and DOUBLE reductions, duplicate and NULL inputs, NaN, both infinities, sums beyond the decimal range and finite inputs outside decimal range. The error fixture checks that an aggregate-local filter excludes the failing value while `COUNT(d)` still counts it. `SqlVectorizedEquivalenceTests` binds supported computed and DOUBLE keys, and checks that collated and grouping-set keys, `SUM(DISTINCT ...)` and `MEDIAN` report `none`. `SqlVectorizedExecutionTests` and `SqlVectorizedDoubleCancellationTests` cover cancellation. |
| OPTIMIZER-17 | `SqlVectorizedV1Tests.MixedOrderKeepsCrossBatchPeers` checks typed results, stable peers and full-tuple ties for mixed INTEGER, BIGINT, DOUBLE, VARCHAR and TEXT terms with explicit direction and null placement. It checks the `int.MaxValue` boundary, percentage pages and zero source reads at 0%. `MixedOrderWithCollationFallsBack` checks the row plan on the same fixture. `SqlVectorizedTiesTests`, `SqlVectorizedFullSortTests`, `SqlVectorizedPercentOrderTests` and `SqlVectorizedSortFallbackTests` exercise empty input, additional page shapes and unsupported sort terms. |

The packaged Native AOT smoke entry point calls [grouped DOUBLE and distinct checks](../samples/Smoke/VectorizedGroupChecks.cs) and [mixed ordering and paging checks](../samples/Smoke/VectorizedSortChecks.cs). The TUnit differential tests select the three execution paths through internal switches. The packaged consumer exercises the default SQL path through the public API.

The specification of OPTIMIZER-16 now matches the implementation: supported computed and DOUBLE grouping keys use the vector path, and the listed other shapes fall back. The [qualification report](readiness-audit/R18-qualification.md#acceptance-evidence-limits) records the remaining limits of the evidence.

### Evidence

`SqlVectorizedGroupedDoubleTests` and `SqlVectorizedDistinctTests` compare grouped and global results across execution modes. `SqlVectorizedSelectTests` exercises validity filters on full and previously filtered batches. `SqlVectorizedNullableAggregateBenchmarks` compares these aggregate paths with row execution on 65,536 readings.

- **Equivalence:** `SqlVectorizedEquivalenceTests` runs every lowered shape on the row engine, the scalar reference kernels and the vector kernels (selected per flow with the internal `SqlVectorization` switch). It compares every value and its CLR type, for 0, 1, 2047, 2048 and 5000 rows. The data has nulls, negative values, BIGINT extremes, fractional doubles, null keys, an all-null column and empty filter results. It also checks 64-bit sums beyond the `long` range, DOUBLE NaN and overflow errors, and that unsupported shapes report `none` and keep their results.
- **Cancellation:** `SqlVectorizedExecutionTests` cancels the statement token at record 3000, inside the second batch, for global, filtered and grouped plans. The row engine and both kernel modes stop at that record. A pre-canceled token reads no record. `SqlVectorizedPredicateTests` covers predicate parsing and the nesting bound.
- **Allocation:** `SqlVectorizedExecutionTests` measures one execution over 4096 and 65 536 records on the row engine and both kernel modes. Allocation must grow by less than 4 KiB, while the large input has 16 times the records and batches. `SqlVectorizedBenchmarks` compares the row engine and lowered plans with `[MemoryDiagnoser]`.

One `ShortRun`-style pass of `SqlVectorizedBenchmarks` (same machine and caveats as the [local measurements](#local-measurements), 2026-12-19, 65 536 table rows) measured row engine → lowered mean time and allocated bytes per statement:

| Query | Time (ms) | Allocated (KB) |
| --- | --- | --- |
| Global `COUNT(*)`, `SUM`, `MIN`, `MAX` | 28.7 → 9.3 | 26.5 → 72.4 |
| Filtered (`a > 10 AND b < 50000`) | 20.5 → 11.0 | 48.0 → 102.8 |
| Grouped by INTEGER, filtered | 23.9 → 13.2 | 53.6 → 105.3 |
| DOUBLE `SUM`, `AVG` (decimal sum) | 17.9 → 11.9 | 18.1 → 47.7 |

Both paths allocate a fixed amount per statement. The lowered plan allocates more because of its fixed column and selection buffers. Most of the remaining time is reading records from the table snapshot.

### Nullable aggregate measurements

A Windows x64 .NET 10 in-process run of `SqlVectorizedNullableAggregateBenchmarks` used 65,536 rows, 16 groups, 3 warmups and 12 measurement iterations. The table reports median time and managed allocation per statement. Global distinct timing varied substantially on the row engine, so these numbers are specific to this workload.

| Query | Row median | Batch median | Row allocation | Batch allocation |
| --- | ---: | ---: | ---: | ---: |
| Integral distinct count | 14.43 ms | 8.68 ms | 21.14 KiB | 28.00 KiB |
| Grouped DOUBLE count, sum, average and extrema | 34.67 ms | 15.21 ms | 57.17 KiB | 66.74 KiB |
| Grouped integral distinct count | 16.25 ms | 11.72 ms | 146.99 KiB | 158.03 KiB |

The batch path trades additional per-statement memory for lower measured time. Unfiltered queries skip the selection buffer. Grouped queries omit global reduction storage. Distinct sets grow with value cardinality, and grouped state grows with the number of groups.

### Grouping by site and device

`SqlGroupKeyBenchmarks` loads 16,384 telemetry records. Each invocation groups
by a text site and integer device, computes AVG and COUNT, and orders the result.
Setup compares every output value with the row engine. The following local
Windows x64 .NET 10 BenchmarkDotNet run used two warmups and eight 100 ms
iterations in process. Timings include result materialization.

| Groups | Row mean | Vectorized mean | Row allocated | Vectorized allocated |
| ---: | ---: | ---: | ---: | ---: |
| 16 | 24.45 ms | 8.75 ms | 57.83 KB | 66.85 KB |
| 4,096 | 12.19 ms | 9.91 ms | 3,240.29 KB | 3,105.16 KB |

The small result still pays for per-execution grouping buffers. The first
implementation used a separate dictionary to count rows and another for DOUBLE
states. It allocated 90.22 KB and 5,541.70 KB respectively on the same two
datasets. Counting in the tuple table and indexing rented DOUBLE storage by
group ID reduced this cost. Group keys and distinct values remain in memory
until execution finishes. Workloads with more distinct groups require more
memory. These measurements describe a shared development host.

### Computed telemetry reductions

`ComputedReductionBenchmarks` groups 8,192 records by sensor. The query sums
twice the reading for active records and counts distinct reading remainders
across all records. Setup verifies that the vector plan includes the
aggregate filter and computed input stages. Both paths materialize the result.

| Path | Mean per query | Allocated per query |
| --- | ---: | ---: |
| Row reference | 1,616.3 µs | 346.50 KB |
| Vector batches | 967.6 µs | 65.23 KB |

These local BenchmarkDotNet results used .NET 10.0.14 on Windows 11 x64
with an Intel Core i7-12650H, three warmups and six measured iterations
in process. Allocation includes query binding and returned rows. Rented
buffers can be reused between iterations. The figures apply to this fixture
and do not measure peak memory or disk I/O.

### Calendar and timestamp batches

Direct `DATE` and unzoned `TIMESTAMP` columns use signed 64-bit lanes for SQL comparison, ordering and grouping. The two types keep separate domains. Dates use days from 1970-01-01 and timestamps use microseconds from the same epoch. Validity masks distinguish missing readings from zero. The two infinity markers sort outside all finite counts, including dates and timestamps beyond the CLR calendar range.

```sql
SELECT COUNT(*) AS readings, MIN(observed) AS first_seen, MAX(observed) AS last_seen
FROM telemetry
WHERE observed >= TIMESTAMP '2026-01-01 01:00:00'
  AND observed <  TIMESTAMP '2026-01-01 03:00:00';
```

Use `EXPLAIN` to check for `scan, filter, aggregate`. Typed constants on either side of a comparison and same-type column pairs can be evaluated in batches. Supported predicates include `BETWEEN`, constant `IN` lists, SQL null checks, `IS DISTINCT FROM` and their negations. Comparisons mixing a date and a timestamp use the row engine, which handles type promotion.

The same encodings support nullable grouping keys, aggregate-local filters, `COUNT`, `COUNT(DISTINCT ...)`, `MIN`, `MAX`, output `DISTINCT`, full sorts and bounded top-N. Selected and grouped values retain their temporal representation. Numeric arithmetic and statistical reducers cannot treat temporal storage counts as ordinary numbers. Time-zone-aware timestamps and other timestamp precisions remain outside this path.

`SqlTemporalFilterTests`, `SqlTemporalReductionTests` and `SqlTemporalOrderingTests` compare the row engine, scalar batches and vector batches. The fixtures include one microsecond before the epoch, nulls, infinities, tied secondary sort keys and a partial final batch. `SqlTemporalLaneTests` exercises conversion boundaries and extended finite counts.

## Not lowered

These are outside the lowered shapes. They run on the row engine, which remains the reference path:

1. Windows, set operations and recursion outside their bounded paths, and joins without a finite byte budget. Unsupported projection expressions, ordering terms and distinct keys also fall back.
2. Dynamic LIKE-family patterns, linguistic comparisons, compound regular expressions, predicates on decimal, unsupported temporal and nested types, unsupported arguments and predicates, and aggregates outside the inventory.
3. Unsupported expression grouping keys, grouping sets, and aggregates with unsupported `FILTER` predicates, ordering or `DISTINCT` outside supported `COUNT` inputs.
4. CSV, JSON, Parquet, view, CTE and derived-table sources. `SqlVectorizedMatrixTests` checks results against direct-table or row execution and verifies the relevant `EXPLAIN` stages.

### Measurement limits

- Gathered-path performance: selected and dictionary reductions go through a 256-row gather and are not faster than the scalar reference.
- Controlled-hardware baselines: the measurements above come from a shared developer machine.
