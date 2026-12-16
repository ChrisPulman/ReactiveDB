# Building and verifying ReactiveDB

Install the .NET 11 SDK, the .NET 10 runtime and the host Native AOT toolchain. Run from the solution directory. Repeat the framework-specific commands with `net11.0`.

```sh
dotnet build ReactiveDB.slnx -c Release -warnaserror
dotnet run --project tests/ReactiveDB.Tests -c Release -f net10.0 -- --coverage --coverage-output-format cobertura --coverage-output coverage.xml
dotnet publish samples/Smoke -c Release -f net10.0 --use-current-runtime -o native
dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*" --job short
```

Run the published Smoke executable. Exit code zero means reactive insertion, SQL table creation, query-derived tables, mixed-schema recovery, transactional SQL inserts, updates and deletes with RETURNING, mapped SELECT, ordered DISTINCT ON, typed and SQL PIVOT and UNPIVOT, aggregation, joins, CSV, signal collection, common table expressions, derived tables, generated series, scalar arithmetic and functions, pattern matching, computed aggregate filters, window ranking, named windows, non-null offsets, frame exclusions, moving sums, literal queries, journal recovery and compaction succeeded. The [CI workflow](../.github/workflows/verify.yml) checks both frameworks on Windows, Linux and macOS. Coverage measures the ReactiveDB library.

The BenchmarkDotNet comparison builds 1,000 integer entries. A preliminary .NET 10 Windows x64 ShortRun allocated 54.73 KB with the builder and 584.68 KB with repeated immutable additions. The timing intervals overlapped. Rerun on target hardware for throughput decisions.

The [lag benchmark](../benchmarks/ReactiveDB.Benchmarks/WindowBenchmarks.cs) sums preceding values across 10,000 rows and 16 interleaved partitions. A Windows x64 .NET 10 in-process ShortRun measured 232.0 µs and 131.95 KB for buffering partition lists and directly summing their elements, versus 477.4 µs and 2.63 KB for consuming every pair from the streaming lag operator. The buffered baseline does less work because it does not emit individual results.

The [SQL window benchmark](../benchmarks/ReactiveDB.Benchmarks/SqlWindowBenchmarks.cs) evaluates rank and lag on 10,000 generated non-null integers. Sharing one ordering allocated 3.38 MB per query compared with 3.73 MB for two separate sort orders. The [moving sum benchmark](../benchmarks/ReactiveDB.Benchmarks/FrameBenchmarks.cs) uses a 100-row frame over consecutive unique integers. In the same run, `ROWS`, `GROUPS` and numeric `RANGE` each allocated 3.68 MB. Replacing a list of peer boundaries with moving cursors reduced the `GROUPS` result from 3.81 MB. Timing intervals overlapped for these SQL comparisons.

The [journal benchmark](../benchmarks/ReactiveDB.Benchmarks/JournalBenchmarks.cs) starts with 100,000 integers and commits one insert per operation, with 128 operations per iteration. A Windows x64 .NET 10 ShortRun measured 2.276 ms and 10.51 KB allocated per commit with compaction deferred, compared with 7.368 ms and 2,584.42 KB when checkpointing after every insert. Timing intervals overlapped. The deferred measurement excludes subsequent compaction and recovery, so choose a checkpoint interval with journal size and restart time in mind.

The [ordering benchmark](../benchmarks/ReactiveDB.Benchmarks/OrderBenchmarks.cs) reads ten rows after ordering 10,000 integers by two keys. A Windows x64 .NET 10 ShortRun measured 411.8 µs and 482.37 KB with SQL `LIMIT 10`, compared with 3,835.0 µs and 1,504.65 KB when sorting all matches and stopping the consumer after ten rows. Timing intervals overlapped. The bounded plan still evaluates both keys on every input row.

The [series benchmark](../benchmarks/ReactiveDB.Benchmarks/SeriesBenchmarks.cs) calculates count, sum, minimum, maximum and average over 10,000 integers. A Windows x64 .NET 10 ShortRun measured 19.00 µs and 15.64 KB for endpoint calculations and 1,573.82 µs and 1,194.13 KB for a scan forced by an always-true `WHERE i IS NOT NULL` predicate. Both timings include query binding. The scan measurement includes predicate evaluation. The shortcut for simple reductions saved 0.98 KB per invocation on each path compared with parsing every projection as a scalar expression. Both elapsed times increased between runs, so these measurements establish an allocation saving only for the shortcut.

The [cast benchmark](../benchmarks/ReactiveDB.Benchmarks/CastBenchmarks.cs) sums 10,000 text fields with `TRY_CAST(value AS INTEGER)`. Every tenth field contains invalid text. A Windows x64 .NET 10 ShortRun measured 606.5 µs when every input went through the decimal parser and 410.2 µs with direct integer parsing followed by decimal fallback. Both runs allocated 219.38 KB per query. The timing intervals overlap. The test excludes formatting the input strings.

The [ordered aggregate benchmark](../benchmarks/ReactiveDB.Benchmarks/OrderedAggregateBenchmarks.cs) selects the highest of 10,000 generated integers. A Windows x64 .NET 10 ShortRun measured the following means and allocations per query, including binding.

| Query strategy | Mean | Allocated |
| --- | ---: | ---: |
| Sort a derived table and take the first value | 6,422.55 µs | 3,621.21 KB |
| Retain one candidate with a computed key, `FIRST(i ORDER BY i + 0 DESC)` | 1,119.89 µs | 716.34 KB |
| Resolve the endpoint directly, `FIRST(i ORDER BY i DESC)` | 17.36 µs | 11.21 KB |

The computed key forces a scan and includes arithmetic costs. The direct endpoint optimization applies to unfiltered series. The derived-table timings varied widely, so use the allocation figures and rerun on target hardware before drawing throughput conclusions.

The [non-null window benchmark](../benchmarks/ReactiveDB.Benchmarks/NonNullBenchmarks.cs) runs `LAG` and `LEAD` on 10,000 rows with every tenth value present. Using identical argument text lets both functions share prefix counts and compacted values. A Windows x64 .NET 10 in-process ShortRun allocated 5.60 MB per shared query and 5.71 MB when using different casing to force separate indexes. Timing intervals overlapped.

The [join benchmark](../benchmarks/ReactiveDB.Benchmarks/JoinBenchmarks.cs) joins two series of 500 non-null integers on Windows x64 with .NET 10. Before indexing null-safe equality, a ShortRun measured 10.403 ms and 385.18 KB per `IS NOT DISTINCT FROM` query. After indexing it, another in-process ShortRun measured 157.6 µs and 466.44 KB. The hash index trades memory for fewer comparisons. In the second run ordinary equality measured 154.7 µs and 459.24 KB, and `USING` measured 167.1 µs and 451.55 KB. The timing intervals overlap among the indexed variants. These results describe non-null keys with one match each.

The [three-way join benchmark](../benchmarks/ReactiveDB.Benchmarks/JoinChainBenchmarks.cs) joins three series of 1,000 integers on a shared key. A .NET 10 Windows x64 in-process ShortRun measured 1.33 MB per chained query and 1.72 MB with an intermediate derived table. The means were 636.4 µs and 702.3 µs respectively. Native compilation was running concurrently and timing intervals overlapped, so the run supports an allocation saving only.

The [recursion benchmark](../benchmarks/ReactiveDB.Benchmarks/RecursionBenchmarks.cs) counts 1,000 successive integers on Windows x64 with .NET 10. An in-process ShortRun measured 476.44 KB and 251.7 µs for `UNION ALL`, and 547.88 KB and 289.8 µs for `UNION`. The timing intervals overlap. The latter query retains a set of visited rows to remove duplicates. Use `UNION ALL` when duplicate paths are intentional or the sequence is known to be unique and finite.

The [keyed recursion benchmark](../benchmarks/ReactiveDB.Benchmarks/KeyedRecursionBenchmarks.cs) advances 256 counters through 16 generations and materializes 256 final rows. Run `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter "*KeyedRecursionBenchmarks*" --job short --inProcess`.

| Strategy | Mean per query | Allocated |
| --- | ---: | ---: |
| Group all generated rows by key and take the maximum | 713.7 µs | 549.09 KiB |
| Keep the last value per key | 655.1 µs | 503.20 KiB |
| Maintain a running maximum per key | 787.4 µs | 551.61 KiB |

These Windows x64 .NET 10 short runs have overlapping timing intervals. Taking the last value works here because every counter increases. For `UNION ALL` without a `recurring` reference, building the reduced rows only at completion lowered allocations for the maximum from 821.65 to 551.61 KiB per query. Queries reading accumulated results still publish each generation.

The [subquery benchmark](../benchmarks/ReactiveDB.Benchmarks/SubqueryBenchmarks.cs) compares 500 outer integers with 250 inner integers. In two Windows x64 .NET 10 in-process ShortRuns, replacing per-row scans with a hash index reduced the mean for `= ANY` from 1,192 µs to 66.87 µs and raised allocations from 161.16 KB to 168.52 KB. Tracking the extrema reduced `> ALL` from 1,217 µs to 74.75 µs and allocations from 161.16 KB to 152.81 KB. The optimized `IN` and `= ANY` timing intervals overlapped. These measurements cover a single input size and distribution.

The [correlation benchmark](../benchmarks/ReactiveDB.Benchmarks/CorrelationBenchmarks.cs) probes a 250-value series from 500 outer rows. Windows x64 .NET 10 in-process ShortRuns measured the following per query. The scalar query emits 500 rows, while each predicate emits 250.

| Query | Repeated scan mean | Direct lookup mean | Repeated scan allocation | Direct lookup allocation |
|---|---:|---:|---:|---:|
| Correlated `EXISTS` | 3,103 µs | 225.8 µs | 2,431.08 KB | 159.52 KB |
| Correlated scalar | 4,209 µs | 262.3 µs | 3,212.44 KB | 211.35 KB |

The independent `IN` baseline varied from 71.29 µs to 115.4 µs across these runs. Timing ratios are workload-specific. Keeping a single result inline reduced allocations by another 15.62 KB per 500 probes compared with the intermediate direct lookup implementation. These figures cover integer series, not the cost of building a hash index for stored rows.

## SQL table creation

Run the [creation benchmarks](../benchmarks/ReactiveDB.Benchmarks/SqlCreateBenchmarks.cs) with `--filter "*SqlCreateBenchmarks*" --job short --inProcess`. Both operations create and populate a table from the same 1,000 two-column rows in one transaction. One infers a schema and assigns hidden identities. The other declares a primary key.

| Windows x64, .NET 10 | Initial mean | Final mean | Initial allocation | Final allocation |
|---|---:|---:|---:|---:|
| Create from query | 620.8 µs | 333.6 µs | 417.94 KB | 340.03 KB |
| Declare primary key and insert | 260.5 µs | 337.7 µs | 384.92 KB | 314.86 KB |

The revised code reuses already converted integers, avoids capturing a row in a delegate to build its key, and uses a per-table sequence for hidden identities. Both cases allocated less. The primary key case had a higher mean time in the final short run. Timing confidence intervals overlap for both cases.

## SQL write benchmarks

Run the [SQL write benchmarks](../benchmarks/ReactiveDB.Benchmarks/SqlWriteBenchmarks.cs) with `--filter "*SqlWriteBenchmarks*" --job short --inProcess`. Each operation creates a catalog and inserts 1,000 rows from a query. The third case also updates every row in the transaction. The fourth submits a second batch with 1,000 matching keys. The fifth returns both columns and checks the sum of the amounts.

| Operation | Mean on Windows x64, .NET 10 | Managed allocation |
|---|---:|---:|
| Insert with matching column names | 144.1 µs | 260.13 KB |
| Insert with positional remapping | 193.0 µs | 469.38 KB |
| Matching insert and arithmetic update | 386.5 µs | 651.33 KB |
| Matching insert and conflict update | 473.4 µs | 885.41 KB |
| Matching insert with `RETURNING *` and sum check | 191.4 µs | 388.09 KB |

The first `ReturningBatch` run used a dictionary for every result row and allocated 677.59 KB. Sharing column positions across returned rows reduced this to 537.16 KB. Applying the same layout to the input query reduced it to 396.43 KB. Reserving space for the accepted batch brought the final allocation to 388.09 KB. The initial mean was 241.4 µs. Timing confidence intervals overlap, so rerun on the target host before drawing throughput conclusions.

Matching column names let the factory read the projected row directly. Update selectors are bound once per statement. The conflict case preallocates the key set and updates unchanged keys directly.

## SQL constraint benchmarks

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlConstraintBenchmarks*' --job short --inProcess` to measure indexed writes. The insert creates a checked table with a primary key and a unique code, then loads 1,000 rows. The conflict update finds one existing row by code and increments its amount.

| Windows x64, .NET 10.0.14 | Concurrent key tracking | Statement-local set | Repeat with local set |
| --- | ---: | ---: | ---: |
| Insert batch mean | 1,082 µs | 1,014 µs | 1,414 µs |
| Insert batch allocated | 580.22 KB | 495.53 KB | 495.84 KB |
| Conflict update mean | 23.63 µs | 43.76 µs | 27.20 µs |
| Conflict update allocated | 22.63 KB | 21.72 KB | 21.72 KB |

The isolated SQL writer can iterate its own set directly, avoiding a copy of the changed keys. Both runs allocated less. The update means were higher and the short runs had overlapping confidence intervals. These measurements do not establish a throughput improvement.

## Foreign key benchmarks

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlForeignBenchmarks*' --job short --inProcess`. Setup creates two parents and a population of children referencing the first. Each parent update changes a non-key value. Each child write moves one existing row between parents by primary key.

| Operation on Windows x64, .NET 10.0.14 | Child rows | Mean | Allocated |
| --- | ---: | ---: | ---: |
| Parent update | 1,000 | 9.55 µs | 8.75 KB |
| Parent update | 100,000 | 10.15 µs | 8.75 KB |
| Move child | 1,000 | 18.57 µs | 19.78 KB |
| Move child | 100,000 | 12.69 µs | 20.22 KB |

The parent write allocated the same amount at both sizes. The child write allocated 0.44 KB more at the larger size. Timing intervals overlap, so these short runs cannot establish a speed difference.

## Indexed equality lookups

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlIndexBenchmarks*' --job short --inProcess`. The benchmark captures two snapshots of the same 100,000 rows, before and after creating a unique index on code and a non-unique index on category. Setup verifies the expected counts for both access paths. Each measurement parses SQL and counts the results.

| Windows x64, .NET 10.0.14 | Scan mean | Lookup mean | Scan allocated | Lookup allocated |
| --- | ---: | ---: | ---: | ---: |
| Code, one match | 6,688.87 µs | 9.97 µs | 15.75 KB | 15.63 KB |
| Category, 100 matches | 6,099.98 µs | 28.79 µs | 21.96 KB | 21.94 KB |

A second run with the same data also favored both lookups. These short runs measure selective reads. They exclude index construction, ongoing write costs and the memory retained by the index.

## Schema changes

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlAlterBenchmarks*' --job short --inProcess`. Setup checks the population of a two-column table with a primary key. The metadata case repeatedly sets a default. The rewrite case evaluates `USING id` for each row and rebuilds its primary index.

| Windows x64, .NET 10.0.14 | Rows | Mean | Allocated |
| --- | ---: | ---: | ---: |
| Set default | 100 | 9.54 µs | 12.69 KB |
| Set default | 10,000 | 9.36 µs | 12.69 KB |
| Rewrite values | 100 | 22.10 µs | 25.48 KB |
| Rewrite values | 10,000 | 1,721.60 µs | 1,340.33 KB |

Sharing immutable rows kept the measured allocations for setting a default constant at both sizes. These are separate operations with different semantics. Results exclude journal writes, secondary indexes and foreign key validation.

## View lookups

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlViewBenchmarks*' --job short --inProcess`. Setup checks that direct and view queries each return one row from a 10,000-row table. Both use the same primary key predicate.

| Windows x64, .NET 10.0.14 | Mean | Allocated |
| --- | ---: | ---: |
| View before delegation | 1,012.99 µs | 722.13 KB |
| View with delegation | 9.89 µs | 15.63 KB |
| Direct query in the second run | 9.69 µs | 15.62 KB |

The original view evaluated the source projection for every row before checking the key. The optimized version sends the outer query to the underlying SQL table when the view selects all columns unchanged. Direct and delegated timing intervals overlap in this short run. The measurements do not represent filtered, grouped or joined definitions.

## Generated primary keys

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlSequenceBenchmarks*' --job short --inProcess`. Each operation creates the same schema and inserts 1,000 rows into a fresh database in a single transaction. The explicit query supplies both columns. The generated query supplies only the payload and obtains the same IDs from a sequence.

| Windows x64, .NET 10 | Mean | Allocated per batch |
| --- | ---: | ---: |
| Generated keys with a new column map per row | 380.5 µs | 663.43 KB |
| Generated keys with one reusable column map | 265.5 µs | 398.07 KB |
| Reusable map and a transaction-local counter | 220.2 µs | 288.84 KB |
| Explicit keys in the final run | 200.2 µs | 300.54 KB |

The internal SQL constructor copies values into owned row storage, allowing the writer to reuse its column map. User-supplied row constructors still receive independent maps. The counter writes back to the catalog when the sequence changes or the statement ends. Timing intervals for the two final methods overlap. These in-memory measurements exclude file I/O.

### Generating keys in a SELECT

The same `SqlSequenceBenchmarks` command now also runs a projection that selects `nextval('ids') AS id, i AS payload` for the 1,000 input rows. These results come from a separate short run on Windows x64 with .NET 10.

| Key source | Mean | Allocated per batch |
| --- | ---: | ---: |
| Explicit ID | 189.2 µs | 300.56 KB |
| Column default | 201.6 µs | 288.86 KB |
| Sequence in the source projection | 197.7 µs | 303.42 KB |

Scanning sequence calls using spans reduced the projection's allocation from 304.14 KB to 303.42 KB. The timing intervals overlap across the three methods.

## Individual column defaults

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlDefaultBenchmarks*' --job short --inProcess`. Each operation creates an in-memory table and inserts 100 rows in one transaction. The two statements supply the same quantity using either a literal or the declared default. SQL text construction happens outside the timed region.

| Windows x64, .NET 10 | Mean | Allocated per batch |
| --- | ---: | ---: |
| Explicit values through the original query pipeline | 61.49 µs | 66.59 KB |
| Explicit values through the direct insert parser | 48.68 µs | 48.24 KB |
| Individual defaults through the direct insert parser | 61.01 µs | 47.07 KB |

The direct parser shares column positions across rows and reuses a field buffer. A separate keyword check for defaults measured 65.78 µs and 47.07 KB. Its timing interval overlapped the combined parser's interval, so the implementation keeps one pattern for deferred fields. These short runs measure the complete operation, including the additional SQL text for each default.

## Catalog discovery

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*SqlMetadataBenchmarks*' --job short --inProcess`. Setup creates 100 tables with four columns each. The filtered query requests one table by name. The listing orders all 100 names.

| Windows x64, .NET 10 | Mean | Allocated per query |
| --- | ---: | ---: |
| Four columns, full catalog scan | 64.95 µs | 121.98 KB |
| Four columns, direct name lookup | 20.97 µs | 28.39 KB |
| Table names, intermediate arrays | 25.20 µs | 42.95 KB |
| Table names, direct accessors | 27.82 µs | 33.23 KB |

Exact name lookups still evaluate the SQL predicate against the original spelling. Direct table accessors reduced allocations for the listing. The listing time intervals overlap in this short run.

## Joined writes

Run `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter "*SqlMutationJoinBenchmarks*" --job short --inProcess`. Each update matches all 256 target keys to 256 source rows. The scan includes a redundant nonnegative key test to force general predicate evaluation.

| Predicate | Mean per statement | Allocated |
| --- | ---: | ---: |
| Equality plus nonnegative key test | 841.5 µs | 140.36 KiB |
| Direct equality with a lookup | 100.8 µs | 156.63 KiB |

On Windows x64 with .NET 10.0.14 the lookup used about 16 KiB more per statement and took about one eighth of the time. This three-iteration run includes predicate evaluation, row reconstruction and commit. The results depend on source size and key distribution.

### Merge matching

Use the same command with `--filter "*SqlMutationJoinBenchmarks.Merge*"` to measure a matched update using `MERGE INTO`. Both cases check for additional source matches that would change a target twice.

| Match strategy | Mean per statement | Allocated |
| --- | ---: | ---: |
| General scan with nonnegative key test | 1,624.9 µs | 152.83 KiB |
| Direct equality lookup | 118.8 µs | 162.77 KiB |

In this three-iteration Windows x64 run on .NET 10.0.14, indexing the source cost 9.94 KiB more per statement and reduced the mean time by about 93%. The scan evaluates the additional condition. This comparison covers 256 matched updates and does not measure unmatched inserts or deletes.

### Named inputs in writes

Use `--filter "*SqlMutationJoinBenchmarks.Cte*"` with the joined write command. Each case updates 256 targets using unique matching source keys. The first two use an `IN` test and a correlated assignment. The joined case reads the source once.

| Source strategy | Mean per statement | Allocated |
| --- | ---: | ---: |
| Materialized subqueries | 231.5 µs | 299.12 KiB |
| Streaming subqueries | 234.2 µs | 310.74 KiB |
| Joined update | 114.3 µs | 159.84 KiB |

The three-iteration .NET 10.0.14 Windows x64 run showed similar timings for both subquery strategies. Reusing the bound relation directly in the joined update reduced allocations from 185.35 KiB to 159.84 KiB compared with projecting its rows again. These forms differ for duplicate source keys. A scalar assignment rejects multiple matches and a joined update uses the first match.

## Ordered joins

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*OrderedJoinBenchmarks*" --job short --inProcess`. The queries project two columns and count 1,024 pairs. Both inputs have unique integer keys. Positional and equality joins give the same pairs here because the two ascending sequences are identical.

| Join | Mean per query | Allocated |
| --- | ---: | ---: |
| ASOF, ascending right input | 380.7 µs | 329.05 KiB |
| ASOF, descending right input | 398.1 µs | 329.54 KiB |
| Positional | 170.0 µs | 271.77 KiB |
| Equality | 332.6 µs | 468.57 KiB |

The original full sort averaged 511.0 µs and 490.2 µs for ascending and descending ASOF inputs on Windows x64. Checking the order first allows a linear scan and, when needed, a reversal. Mixed partitions still use a comparison sort. These three-iteration measurements had wide confidence intervals. Rerun with representative data before estimating production latency.

## Nested subquery lookups

Use `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*CorrelationBenchmarks.Nested*" --job short --inProcess`. Both methods enumerate 500 scalar results. A middle series of 250 integers matches the outer row, and its scalar expression looks up the same outer key in a third series.

| Middle predicate | Mean per query | Allocated |
| --- | ---: | ---: |
| `b.j = a.i` | 299.5 µs | 207.80 KiB |
| `b.j + 0 = a.i` | 6,027.9 µs | 6,127.49 KiB |

The direct equality lets the engine seek to the candidate before computing the inner expression. Adding zero to the key forces a scan in this implementation. These three-iteration results are from .NET 10.0.14 on Windows x64.

## Lateral joins

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*LateralJoinBenchmarks*" --job short --inProcess`. The equality queries return 500 matching pairs. The page queries stop at 16 pairs and vary the size of the right series.

| Query | Mean | Allocated |
| --- | ---: | ---: |
| Qualified equality `c.j = a.i` | 184.41 µs | 213.16 KiB |
| Bare equality `j = i` | 201.51 µs | 212.86 KiB |
| First 16 pairs, 500 right candidates | 35.61 µs | 50.68 KiB |
| First 16 pairs, 500,000 right candidates | 36.28 µs | 50.70 KiB |

Before moving lookup selection after name resolution, the bare equality scanned the inner series and averaged 6,430.42 µs and 6,122.14 KiB. The optimized query can seek directly to the requested key. The page queries stream the right input without ordering. An inner sort can require a full scan. These are short, three-iteration measurements on .NET 10.0.14 for Windows x64.

## Correlated join predicates

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*JoinOperandBenchmarks*" --job short --inProcess`. Each query compares two 128-row series and returns 128 matches from 16,384 candidate pairs.

| Predicate | Mean per query | Allocated |
| --- | ---: | ---: |
| Scalar subquery reading the left key | 299.4 µs | 96.11 KiB |
| Membership subquery reading the left key | 332.4 µs | 128.38 KiB |
| Existence subquery reading both keys | 2,463.5 µs | 2,133.68 KiB |
| Computed equality `a.i + 0 = b.j` | 539.1 µs | 452.08 KiB |

Before reusing left-only operands across candidates, the scalar case averaged 3,111.9 µs and 1,874.09 KiB. The membership case averaged 3,745.0 µs and 5,970.37 KiB. The two-sided query still evaluates its subquery for each pair. The computed equality exercises the general predicate path. It does not measure a direct hash join. Measurements used three iterations on Windows x64 with .NET 10.0.14.

## Grouping sets

Run `dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter "*GroupingSetBenchmarks*" --job short --inProcess`. Each method computes sums over 4,096 generated rows grouped by two calculated keys, the first key alone and no keys. The 248 detail groups, eight subtotals and one grand total give 257 rows.

| Strategy | Mean per query | Allocated |
| --- | ---: | ---: |
| Three branches with UNION ALL | 1,587.1 µs | 2,626.20 KiB |
| ROLLUP | 883.2 µs | 957.46 KiB |
| Explicit GROUPING SETS | 877.2 µs | 964.27 KiB |

The last two queries read each input once and keep one accumulator per group per set. Both used about 36–37% of the allocations of the three-branch query. The short run used three iterations on Windows x64 with .NET 10.0.14. Costs depend on the number of groups and requested aggregates.

## Selecting one row per group

`DistinctOnBenchmarks` selects the greatest value for each of 32 keys from 4,096 records and orders the winners by value. Run it with the benchmark command above using `--filter "*DistinctOnBenchmarks*" --job short --inProcess`.

| Query | Mean | Allocated per operation |
| --- | ---: | ---: |
| ROW_NUMBER with QUALIFY | 2,459.4 µs | 1,809.29 KiB |
| DISTINCT ON | 534.3 µs | 616.54 KiB |

The three measured iterations on Windows x64 with .NET 10.0.14 used about 66% less managed memory per operation for `DISTINCT ON`. This plan sorts the 32 retained rows. The advantage depends on how many distinct keys survive the scan.

## Turning columns into rows

`UnpivotBenchmarks` emits two named measurements per record from 4,096 generated records. Run the benchmark with `--filter "*UnpivotBenchmarks*" --job short --inProcess`.

| Query | Mean | Allocated per operation |
| --- | ---: | ---: |
| UNION ALL over two scans | 1,478.3 µs | 3.10 MiB |
| UNPIVOT over one scan | 860.3 µs | 1.75 MiB |

On Windows x64 with .NET 10.0.14, the single scan allocated about 44% less memory. These three measured iterations compare full enumeration of 8,192 rows. The queries emit rows in different orders. Neither requests a sort.

## Turning rows into columns

`PivotBenchmarks` reduces 4,096 generated records into 64 groups with four sums each. Run `--filter "*.PivotBenchmarks.*" --job short --inProcess` to compare the SQL plans.

| Query | Mean | Allocated per operation |
| --- | ---: | ---: |
| Four filtered sums | 1,114.9 µs | 999.24 KiB |
| PIVOT with an IN list | 886.8 µs | 997.00 KiB |
| PIVOT with discovered categories | 858.4 µs | 996.61 KiB |

The short run used three measured iterations on Windows x64 with .NET 10.0.14. Both pivot plans allocated roughly the same amount as the filtered sums. Their mean elapsed times were 20–23% lower on this input. Category counts, group sizes and sparsity affect these results.

## Column selection

Run `--filter "*.ColumnSelectionBenchmarks.*" --job short --inProcess` to compare three ways of selecting the same three measurements. Each operation binds a query, reads an asynchronous stream and counts the output rows.

| Projection | One row | Allocated | 4,096 rows | Allocated |
| --- | ---: | ---: | ---: | ---: |
| Explicit names | 7.40 µs | 5.27 KiB | 301.68 µs | 613.13 KiB |
| `* EXCLUDE id` | 9.36 µs | 7.20 KiB | 296.31 µs | 615.06 KiB |
| `COLUMNS('^metric_')` | 10.18 µs | 5.83 KiB | 295.97 µs | 613.68 KiB |

On Windows x64 with .NET 10.0.14, direct prefix comparison reduced one-row allocations from 20.87 KiB to 5.83 KiB compared with evaluating the same selector through the general pattern matcher. The three measured iterations per case were insufficient to rank the 4,096-row timings reliably.

## List storage

Run `--filter "*.ListStorageBenchmarks.*" --job short --inProcess` to compare storing four repeated numbers per row in 1,024 rows. Each operation creates a fresh in-memory database and table. The declared case includes the extra statement to create the table before inserting.

| Layout | Mean | Allocated per operation |
| --- | ---: | ---: |
| Four scalar columns | 219.9 µs | 411.15 KiB |
| Inferred list column | 255.0 µs | 515.06 KiB |
| Declared list column | 221.4 µs | 514.59 KiB |

These are three-iteration samples on Windows x64 with .NET 10. The list cases allocated about 104 KiB more per operation. The timing intervals overlap, so these measurements do not establish a speed advantage. File I/O is outside this benchmark.

The CI coverage gate reads exact class line hits and branch counts, including every condition. Rounded summary rates cannot satisfy it. Run it locally after TUnit produces the report.

```sh
dotnet run --file scripts/TestCoverageGate.cs
dotnet run --file scripts/VerifyCoverage.cs -- tests/ReactiveDB.Tests/bin/Release/net10.0/TestResults/coverage.xml
```

Missing reports, missing library instrumentation and incomplete branch details fail verification.
