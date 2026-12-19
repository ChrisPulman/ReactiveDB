# Sustained capacity workload

For bounded resource qualification without a growing live row set, see the [Native AOT capacity soak](capacity-soak.md).

Run `dotnet run scripts/capacity.cs -- 60 4` from the repository root with a file-based-app capable SDK. Mandatory arguments specify seconds and concurrent writers (1–64). The temporary database is deleted after completion.

Writers insert unique keys alongside a snapshot aggregate reader, active watch, and periodic checkpoints. After draining work and disposing the database, recovery enumerates persisted keys and checks their count against successful writes. A mismatch exits unsuccessfully.

JSON metrics report commits, recovered rows, snapshot reads, watch notifications, checkpoints, elapsed seconds, managed memory endpoints, working set, total database bytes, and mean/maximum write latency. Latency includes write admission and commit; elapsed time includes setup, draining, and recovery.

## Sampled resource use

A single sampler starts with the reader, watch, and checkpoint tasks after the table is created. It runs every 50 milliseconds until the workload stops, then takes a final sample after writers, readers, watches, and checkpoints drain, before the database closes. Recovery after reopen is not sampled. Each sample records:

- `GC.GetTotalMemory(false)` (live managed heap plus garbage awaiting collection; no collection is forced).
- `Environment.WorkingSet`.
- The `.dbrx` file length, combined `.wal` journal segment length, segment count, and every file under the temporary directory, including transient checkpoint files.

`sampledPeak*` fields report the largest values observed among `resourceSamples`. These are sampled maxima, not true peaks: short spikes between samples are missed. `processPeakWorkingSetBytes` is the operating system's high-water mark for the whole process (`Process.PeakWorkingSet64`). That includes runtime, JIT, and recovery overhead. `allocatedBytes` and `maxGenerationCollections` are cumulative process totals at the end of the run.

File enumeration races with checkpoints that remove journal segments. When a listed file disappears before its length is read, the sample skips it and increments `incompleteResourceSamples`. Storage maxima are therefore lower bounds. They measure growth for this unbounded-insert workload only; they do not establish a retention bound, a supported capacity limit, or a service level.

Results depend on hardware, storage, SDK and background load. This verifies graceful reopen, not process-kill or power-loss recovery. Notifications may coalesce. Mean and maximum do not describe latency percentiles. Inserts grow the database without a row cap, so choose duration according to resources.

Optimistic transaction conflicts abandon the attempted key and continue with the next key; committed rows alone enter the recovery count and latency metrics. Other failures propagate. The `recoveryVerified` field is numeric (1 for success, 0 for mismatch).

`conflicts` counts abandoned attempts. Mean and maximum latency cover successful attempts only. `commitsPerSecond` divides committed rows by the reported elapsed duration, including setup, draining and recovery.

A one-second, two-writer local trial on 2026-12-17 committed and recovered 338 rows, performed 59 snapshot reads and four checkpoints, and emitted 333 watch notifications. This short trial validates operation rather than sustained capacity.

A subsequent 30-second, four-writer trial using the `.dbrx` database filename committed and recovered 4,860 rows, counted 9,063 transaction conflicts, completed 1,661 snapshot reads and 120 checkpoints, and consumed 4,846 watch notifications. Reported elapsed time including recovery was 30.58 seconds, throughput was 158.88 commits/second, and final database size was 45,102 bytes.

## Sampled trials

The following trials ran on 2026-12-18 on a Windows machine with 16 logical processors, .NET SDK 11.0.100, and a Release build. Each used four writers. Graceful reopen recovered every committed row in both trials.

| Measure | 30 s | 120 s |
| --- | ---: | ---: |
| Elapsed seconds including recovery | 30.47 | 121.61 |
| Committed and recovered rows | 6,669 | 24,752 |
| Conflicts | 11,572 | 50,133 |
| Checkpoints | 120 | 478 |
| Resource samples (incomplete) | 601 (349) | 2,358 (1,523) |
| Sampled peak managed memory | 89,794,384 | 149,650,224 |
| Sampled peak working set | 155,766,784 | 200,970,240 |
| Process peak working set | 156,483,584 | 204,918,784 |
| Sampled peak `.dbrx` bytes | 62,650 | 244,729 |
| Sampled peak journal bytes (segments) | 16,074 (94) | 18,966 (109) |
| Sampled peak total storage bytes | 81,446 | 497,750 |
| Final storage bytes after reopen | 62,822 | 246,991 |
| Cumulative allocated bytes | 511,006,296 | 1,947,679,384 |
| Max-generation collections | 6 | 7 |
| Mean / maximum write milliseconds | 4.37 / 158.10 | 4.76 / 696.43 |

The `.dbrx` file and managed memory grew with the committed rows, consistent with an in-memory row set and an unbounded insert workload. Sampled journal size remained between about 16 and 19 KB across both durations, which suggests checkpoints reclaimed segments in this workload. The 120-second total storage peak exceeded the sum of the file and journal peaks, indicating transient checkpoint output. Two runs are not enough to establish a trend, bound, or capacity limit.

## Relation to the release methodology

[Technical specification section 24.3](../TechnicalSpecification.md#243-performance-and-capacity-methodology) and acceptance case BUILD-04 in section 24.5 define the qualification target. This workload provides partial evidence only.

Recorded workload parameters:

- Dataset: one `BIGINT PRIMARY KEY` table. Writers claim unique keys from a shared increasing counter; conflicts abandon keys, leaving gaps. No nulls, duplicates, or skew. The table is unbounded.
- Concurrency: the writer count argument, a `COUNT(*)` snapshot reader every 10 milliseconds, one watch, and a checkpoint every 250 milliseconds.
- Durability mode: the default `DatabaseFile.OpenAsync` path with an empty `DatabaseSchema`; the script selects no alternative setting.
- Not recorded: cache state, memory allowance, and power policy.

The following section 24.3 and BUILD-04 requirements remain outside this workload:

- The sampler keeps maxima only; it emits no time series. It does not sample handles, thread-pool delay, queue depth, or retained generations.
- Latency covers completed writes only. It reports mean and maximum, not p50/p95/p99, and it is not sampled independently of completed requests, so stalls can be hidden.
- It does not pin a snapshot or stall a subscriber: the watch reads each notification immediately, and each read uses a fresh `file.Current`. Growth measured here therefore cannot be attributed to held snapshots. The separate [pinned snapshot and stalled watch drill](pinned-snapshot-drill.md) covers one pin and one stalled watch across rewrites and checkpoints, including release and collection, for a single-writer sequence, optionally with one deterministic two-writer conflict. Neither exercise releases pressure sources in turn under concurrent load or exceeds resident memory (BUILD-04).
- Recovery checks the row count after graceful reopen. It does not compare row checksums, verify watch consistency at the end, measure reopen latency, kill the process, or test power loss.
- No agreed per-profile limits exist to compare against. These figures come from development hardware and must not be read as service levels.
