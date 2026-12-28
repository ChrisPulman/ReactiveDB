# End-to-end benchmark workloads

The `ReactiveDB.Benchmarks.EndToEnd` suite measures SQL reads, durable writes, joins, aggregation and recovery against a file-backed database. It provides the evidence for R20 ([#337](https://github.com/ChrisPulman/ReactiveDB/issues/337)). The CI gate enforces the agreed relative limits recorded in [Technical specification section 24.3](../TechnicalSpecification.md#243-performance-and-capacity-methodology).

The code is in `benchmarks/ReactiveDB.Benchmarks/EndToEnd` and uses only the public library API. It is separate from the existing microbenchmarks, the [manual comparison suite](manual-benchmark-comparisons.md) and the [sustained capacity workload](capacity-workload.md).

## Dataset recipe

| Property | Value |
| --- | --- |
| Generator | SplitMix64 implemented in the suite, so output does not depend on `System.Random` or the runtime version |
| Seed | `0x5EED0337`, XORed with the order count |
| Sizes | 1,024 and 16,384 orders (`[Params]`); customers are one eighth of orders (128 and 2,048) |
| Schema | `customers (id BIGINT PRIMARY KEY, region BIGINT, tier BIGINT)` and `orders (id BIGINT PRIMARY KEY, customer_id BIGINT, amount BIGINT, status BIGINT, note TEXT)` |
| Keys | Dense order keys `0..n-1`, inserted in a seeded Fisher–Yates order, 1,024 rows per `INSERT` statement in one transaction |
| Skew | 1 in 32 orders references a missing customer. 23 in 32 reference the hottest eighth of customers; the remainder are uniform |
| Values | Amount uniform 1–10,000. Status uniform 0–3. Region uniform 0–15. Tier uniform 0–3 |
| Nulls and duplicates | One quarter of notes are `NULL`. Others are one of 64 repeated strings `note-0` … `note-63` |
| Selectivity | 64 point probes: 32 existing keys, 16 above the key range and 16 negative. Range reads cover one sixteenth of keys. The scan predicate matches every row |

## Workloads

Each benchmark consumes every result row into a row count and checksum. It then compares them with a reference evaluator computed independently in C# from the generated arrays. A mismatch throws, so BenchmarkDotNet records no measurement for that case. Ordered results mix each row's position into the checksum.

| Class | Method | Operation |
| --- | --- | --- |
| `EndToEndReadBenchmarks` | `PointReads` | 64 sequential `WHERE id = k` queries, half of which match nothing |
| | `ConcurrentPointReads` | The same 64 queries on four concurrent readers sharing one snapshot |
| | `RangeRead` | `WHERE id BETWEEN` selecting one sixteenth of the orders |
| | `NonselectiveScan` | `WHERE amount > 0`, matching every order |
| `EndToEndAnalyticsBenchmarks` | `InnerJoin` | Orders joined to customer regions; orphan orders drop out |
| | `LeftJoin` | Orphan orders retained with a `NULL` region |
| | `StatusAggregate` | `GROUP BY status` with `COUNT(*)`, `COUNT(note)`, `SUM`, `MIN`, `MAX`, ordered |
| | `RegionJoinAggregate` | Join, then `GROUP BY` region with `COUNT` and `SUM`, ordered |
| `EndToEndWriteBenchmarks` | `AppendUpdateDelete` | Three durable commits: insert 256 rows, update them, then delete them. A read between update and delete verifies the batch. Original rows are restored |
| `EndToEndRecoveryBenchmarks` | `ReopenAndScan` | Opens a checkpoint followed by 16 journal commits, replays them, scans every order (verifying replayed amounts) and closes |

Each class loads the dataset during `[GlobalSetup]`, which is excluded from measurement. Read and analytics classes then reopen the file, so queries run against recovered state.

- **Durability mode:** default `DatabaseFile.OpenAsync`. Each commit writes a checksummed journal segment through `FileOptions.WriteThrough`, then publishes it with an atomic rename. Results depend on the storage device and file system.
- **Concurrency:** one caller, except `ConcurrentPointReads` with four readers. Writes run serially.
- **Cache state:** warm. Setup has just written the files, and the in-memory catalog is resident for reads.
- **Memory allowance:** unconstrained. No workload exceeds resident memory.
- **Write journal:** write cycles add journal segments for the whole run. The temporary directory is deleted at cleanup.

### Repeated point queries

The fixture keeps the same 64 SQL string instances between iterations. For a direct
integral primary-key lookup, ReactiveDB can reuse the parsed table name, predicate
and projection while the resolved text stays alive. Every execution checks the
key type and binds column selectors against the caller's snapshot. The weak cache
contains no database, row, cancellation token or transaction. Constructing a new
string with identical characters can require a fresh parse.

The Windows x64 .NET 10 short gate compared revision `0025fb90` with the
point-query change in isolation. Four alternating rounds at 16,384 orders gave
the following medians per operation, including all queries in the operation.

| Workload | Before | After | Before B/op | After B/op |
| --- | ---: | ---: | ---: | ---: |
| 64 sequential lookups | 243.18 µs | 70.84 µs | 130,384 | 53,584 |
| Four readers × 64 lookups | 412.96 µs | 130.28 µs | 691,354 | 215,928 |

These observations cover retained query text on one development machine under
concurrent build load. Measure freshly generated SQL separately when sizing a
deployment. The CI gate compares each platform with its own baseline.

### Hash join storage

For a non-null key the build index stores the first right row directly.
Additional matches share a list allocated on the first duplicate. A four-round
alternating Windows x64 .NET 10 short-gate comparison with the same grouping
implementation on each side measured the following medians. The customer key in
this fixture is unique. Duplicate-heavy joins can have different costs.

| Workload | Orders | List per key | First row inline | Before B/op | After B/op |
| --- | ---: | ---: | ---: | ---: | ---: |
| InnerJoin | 1,024 | 0.796 ms | 0.752 ms | 228,928 | 220,488 |
| LeftJoin | 16,384 | 13.225 ms | 12.801 ms | 2,849,840 | 2,731,104 |
| RegionJoinAggregate | 16,384 | 18.636 ms | 16.933 ms | 2,237,420 | 2,118,684 |

## Measurements

`EndToEndConfig` enables `MemoryDiagnoser`. It adds Min, P50, P95, Max and Op/s columns and exports full JSON, CSV and GitHub Markdown. The percentile columns summarize per-iteration operation means. They are not per-request latency percentiles. Throughput is operations per second for the composite operation described above. Allocation is bytes per operation, together with Gen0 and Gen1 collection counts.

## Running

Verify correctness only. This runs every workload once per size and prints a JSON manifest containing runtime, host, seed, schema and verified row counts and checksums. It takes a few seconds and runs in the [Verify workflow](../.github/workflows/verify.yml) on every platform and target framework:

```text
dotnet build benchmarks/ReactiveDB.Benchmarks -c Release
dotnet run --no-build --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --verify-end-to-end
```

Measure and collect artifacts. The helper refuses to reuse a nonempty `end-to-end` directory:

```text
dotnet run --file scripts/EndToEndBenchmarks.cs -- net10.0 isolated
dotnet run --file scripts/EndToEndBenchmarks.cs -- net11.0 in-process
```

The `end-to-end` directory then contains:

- `commit.txt`, `sdk.txt` and `host.txt`
- `manifest.json` from the correctness run
- `run.log`
- BenchmarkDotNet reports under `bdn/results`
- `executed.txt`

The helper fails unless all 10 methods report a positive measurement count and a positive allocation for both sizes. This check is needed because BenchmarkDotNet exits successfully even when a case fails. `isolated` runs each case in a separate process with a 30-minute build timeout, because the benchmark project takes longer to build than the default two minutes. BenchmarkDotNet 0.15.8 cannot launch .NET 11 child processes, so use `in-process` for net11.0. Validate the report guard with `dotnet run --file scripts/EndToEndBenchmarks.cs -- --self-test`.

The manually dispatched [Benchmarks workflow](../.github/workflows/Benchmarks.yml) has an `end-to-end` job. It runs the isolated net10.0 suite and uploads the directory as `end-to-end-<sha>-<run id>`, including partial evidence after a failure.

## Local smoke results

These results come from one ShortRun on 2026-12-18 (three warm-up and three measured iterations). The host was a shared Windows 11 machine with a 12th Gen Intel Core i7-12650H (16 logical processors), .NET SDK 11.0.100 and BenchmarkDotNet 0.15.8. The correctness manifests were identical on .NET 10.0.14 and .NET 11.0.0. The tables show means; allocations are per operation.

| Workload | Orders | net10.0 isolated | net11.0 in-process | Allocated (net10 / net11) |
| --- | ---: | ---: | ---: | ---: |
| PointReads (64 queries) | 1,024 | 2.03 ms | 1.80 ms | 1,607 / 1,599 KB |
| PointReads (64 queries) | 16,384 | 1.84 ms | 1.84 ms | 1,608 / 1,600 KB |
| ConcurrentPointReads (4 × 64) | 1,024 | 4.43 ms | 3.85 ms | 6,927 / 7,063 KB |
| ConcurrentPointReads (4 × 64) | 16,384 | 3.97 ms | 4.17 ms | 6,928 / 7,051 KB |
| RangeRead | 1,024 | 233 µs | 203 µs | 35.7 / 35.5 KB |
| RangeRead | 16,384 | 3.21 ms | 2.70 ms | 103.2 / 103.1 KB |
| NonselectiveScan | 1,024 | 296 µs | 275 µs | 96.6 / 96.5 KB |
| NonselectiveScan | 16,384 | 3.78 ms | 3.83 ms | 1,177 / 1,177 KB |
| InnerJoin | 1,024 | 594 µs | 510 µs | 247.6 / 247.3 KB |
| InnerJoin | 16,384 | 10.47 ms | 9.62 ms | 3,247 / 3,247 KB |
| LeftJoin | 1,024 | 575 µs | 506 µs | 250.7 / 250.4 KB |
| LeftJoin | 16,384 | 10.75 ms | 9.65 ms | 3,286 / 3,286 KB |
| StatusAggregate | 1,024 | 493 µs | 442 µs | 49.0 / 48.8 KB |
| StatusAggregate | 16,384 | 7.85 ms | 6.25 ms | 49.0 / 48.9 KB |
| RegionJoinAggregate | 1,024 | 619 µs | 599 µs | 215.1 / 214.8 KB |
| RegionJoinAggregate | 16,384 | 12.75 ms | 10.35 ms | 2,171 / 2,170 KB |
| AppendUpdateDelete (3 commits) | 1,024 | 19.65 ms | 11.10 ms | 941 / 941 KB |
| AppendUpdateDelete (3 commits) | 16,384 | 34.72 ms | 18.11 ms | 944 / 943 KB |
| ReopenAndScan | 1,024 | 6.54 ms | 5.53 ms | 1.09 / 1.08 MB |
| ReopenAndScan | 16,384 | 72.18 ms | 46.46 ms | 18.0 / 16.96 MB |

Three iterations on a shared host give wide confidence intervals. For example, the isolated 16,384-order LeftJoin reported a 99.9% error of 26.8 ms on a 10.75 ms mean. The columns differ in runtime, process isolation and time of run, so they are not a runtime comparison. Write cycles depend on write-through storage latency. These figures validate that the suite runs and verifies results. They are not service levels.

## CI performance gate

[Verify](../.github/workflows/verify.yml) compares the PR merge commit with the exact base SHA from the event on the same Linux, macOS or Windows runner. Both .NET 10 builds use the candidate's workload sources and harness with tiered compilation disabled. Manual dispatch compares the selected revision with current main. Each report records the CPU model because a regression can be specific to a processor family. Each OS decides independently.

Every platform starts 16 processes per revision. Four blocks each run base/head, head/base, head/base, base/head. All 32 starts contribute to the first decision. For each of the 22 cases each process discards three warm-up batches and measures nine batches (25 on dispatch). Batches contain 256 scalar operations, two write cycles or recoveries, or eight other operations. Setup is outside measurement. Allocation is process-wide to include asynchronous work. Every process must supply exactly the expected samples for every case.

**Agreed limits** remain **15% elapsed time** and **10% allocated bytes** per operation. Equality passes. The table shows each revision's median of process medians, reciprocal throughput, and the time ratio used for the decision. Compare unrounded values. Allocation uses the median of process medians and also handles a zero baseline.

For timing, sort each revision's process medians. Split at the largest adjacent relative gap above 12% that leaves at least two observations on each side. To reject broad tails, trim a quarter of each cluster from each end (rounded down) for a spread check. The remaining maximum must be at most 1.12 times the remaining minimum in each cluster. All observations contribute to the cluster medians. These criteria identify modes and leave the agreed limits unchanged. When both revisions split, compare fast to fast and slow to slow by median and gate on the larger ratio (marked `modes`). A 16% regression confined to the slow mode fails even if the candidate happens to get more fast starts.

Otherwise use the median of 16 candidate/base ratios, pairing each process with the adjacent start of the other revision. Pairing limits the effect of drift between blocks. This estimator can miss a rare or newly appearing mode, a change in mode frequency, or a regression that merges two modes. Noise can also create a spurious split. The report and raw process boundaries allow investigation. Raw TSV, comparison, exact revisions, SDK and host details are uploaded even after a failed comparison.

**Second measurement:** a case above a limit is measured once more with 32 processes per revision in the same order. Only the new samples decide, with the same limits, and there is no third measurement. Concurrent reads need this: on an AMD EPYC 7763 the process medians of one unchanged revision ranged from 38 to 81 µs. The following estimates draw processes at random from the 32 measured medians of `ConcurrentPointReads/16384` in [run 52174283893](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52174283893), with 8,000 trials per row.

| Slowdown of this case | Fails with one measurement | Fails with both |
| --- | ---: | ---: |
| None (false failures) | 4.3% | 0.04% |
| 16% | 59% | 37% |
| 25% | 90% | 87% |
| 50% | 99.7% | 99.7% |

Small slowdowns of such a noisy case can be missed. Cases with steady times are not affected.

### Synthetic checks

Run `dotnet run --file scripts/TestPerformanceGate.cs -c Release -- --output Detailed`. The TUnit simulation uses SplitMix64 seed 7763, 10,000 trials, 16 independent starts per side and equal chances of 188 or 238 µs. Each process median has independent uniform multiplicative jitter from −1% through +1% in 0.01 percentage point steps. The same simulated candidate is also evaluated with a 16% slowdown on both modes and on the slow mode alone.

| Per-case scenario | Failed comparisons | Rate |
| --- | ---: | ---: |
| Equal revisions (false failures) | 2 | 0.02% |
| Both modes 16% slower (detection) | 9,990 | 99.90% |
| Slow mode alone 16% slower (detection) | 9,738 | 97.38% |

These are conditional per-case estimates. They do not predict whole-job failure rates or model correlated host load, thermal drift, unequal mode probabilities, or the chance of drawing an EPYC 7763. A regression visible only on that CPU requires a run there. Separate deterministic fixtures exercise unequal counts, constant slowdown, equality at both thresholds and increased allocation.

Dispatch **Verify ReactiveDB** manually for 25 measured batches per case and round instead of nine. For local measurement of the current checkout:

```text
dotnet build benchmarks/ReactiveDB.PerformanceGate -c Release -f net10.0
dotnet run --no-build --project benchmarks/ReactiveDB.PerformanceGate -c Release -f net10.0 -- measure short
dotnet run --no-build --project benchmarks/ReactiveDB.PerformanceGate -c Release -f net10.0 -- measure short ScalarSql/1 RangeRead/1024
```

Naming cases after `measure short` times only those cases. `compare <main.tsv> <candidate.tsv> <short|long> <rounds>` accepts `--failed <file>` to write the failing case names and `--only <file>` to compare only the cases listed in a file. Keep both binaries and their reports separate when comparing locally, following the workflow build steps. Use hosted results rather than timings from a shared development machine.
