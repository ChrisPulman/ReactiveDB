# Sustained storage capacity

The Native AOT soak tests **fixed live data under repeated durable writes**. It complements the [append capacity workload](capacity-workload.md), whose table grows with every commit, and the [pinned snapshot drill](pinned-snapshot-drill.md), which isolates individual snapshot lifetimes. It uses `CheckpointPagedAsync` (4 KiB pages); the generation-3 allocated checkpoint scale drill is separate.

## Reproduce

Publish from the repository root with .NET 11 SDK, targeting either `net10.0` or `net11.0`. Use a disposable output directory.

```sh
dotnet publish scripts/CapacitySoak -c Release -f net11.0 --use-current-runtime -warnaserror -o "$out"
"$out/CapacitySoak"
DOTNET_GCHeapHardLimit=8000000 "$out/CapacitySoak" long
DOTNET_GCHeapHardLimit=10000000 DOTNET_EnableDiagnostics=0 "$out/CapacitySoak" beta
```

On Windows, run `CapacitySoak.exe`, setting `$env:DOTNET_GCHeapHardLimit = '8000000'` before the long run. The value is hexadecimal; the native child verifies that the GC sees exactly 128 MiB. The limit covers the managed GC heap, not total process RSS. The `beta` profile requires `DOTNET_GCHeapHardLimit=10000000` (256 MiB). Each profile uses an isolated database under the process temporary directory, removed after the run. The short profile is exercised by the [Verify ReactiveDB workflow](../.github/workflows/verify.yml) on hosted Ubuntu and Windows for both target frameworks. Every run prints platform metadata, a resource series and either a final `PASS` line or a failing invariant.

## Workload and bounds

The short profile seeds 2,049 rows and runs 12 measured epochs. Long mode seeds 32,769 rows and runs at least 12 epochs and two minutes under the 128 MiB cap. Beta mode uses the same live rows for at least 60 measured minutes. It sets a shared SQL statement budget of 32 MiB, with a maximum 16 MiB lease per statement. It checks for actual reservations and zero bytes held at the warm baseline and after recovery. The data consists of consecutive `BIGINT` keys, a fixed-width revision and a distinct 73-byte ASCII payload per key. There are no nulls, duplicates or skew. Both row counts leave a one-row tail after the 512-row seed batches, and the checkpoint spans multiple 4 KiB pages. The temporary store is freshly created; no cold-cache or hardware flush claims are made. The cancellation deadline is 15 minutes for short and long and 75 minutes for beta, including setup and cleanup.

Two concurrent writers start from the same version, each rewriting half of the keys. The optimistic loser must retry. Each epoch performs four such pairs while a reader queries its original snapshot, an active watch drains committed versions, and a second watch stays suspended on a distinct generation. Sixteen short-lived watches per epoch start a pending wait, then cancel and dispose before the next commit. The drill checks that cancelled waits and previously measured, superseded generations are collectable while the two intentional pins remain live.

After each write epoch, the writers drain before checkpointing so the storage sample has no enumeration races. Each cycle also checks every row in key order. This exercises both point lookups and ordered scans before the baseline is captured and throughout the measured workload. The two paths can initialize different query machinery. The historical trials below predate the per-cycle ordered check. The WAL may contain at most ten segments (eight from the epoch plus two for initial setup) and 16 MiB before a checkpoint, and must be empty afterwards. Total on-disk file length must equal the checkpoint plus its lease sidecar, with no staging files left over. After two warm-up cycles the checkpoint and total lengths must stay exactly flat. At the same boundaries the collected managed heap may grow at most 8 MiB, working set at most 96 MiB, and Windows process handles or Linux open file descriptors at most 16 over the warm baseline. These are regression budgets for this profile, not service levels or engine maxima.

The report shows steady-state resource samples after checkpoint and forced collection, and the operating system's peak working set for the whole run. Checkpoint/WAL numbers are file lengths, not allocated blocks. The tests do not measure write-time storage peaks, device amplification or independent latency percentiles. The test scans the original pinned snapshot, the stalled watch snapshot and the latest version against every expected key, revision and payload. It releases the reader first and the stalled watch second, verifies both old generations become collectable, then commits another pair. Graceful reopen must recover that pair from the WAL and deliver the recovered version to a new watch.

## Earlier capacity measurements

Native AOT `net11.0` runs on 2026-12-19 used an Intel Core i7-12650H (16 logical CPUs) under Windows' High performance power plan, including Fedora 45 under WSL2. The Windows SDK is 11.0.100; Fedora used 11.0.100-rc.3.26522.148 and Linux-native `/tmp`. Other work ran on the same machine, so the timings are not controlled platform comparisons.

| Platform and profile | Rows | Last epoch (s) | Committed write pairs | Canceled waits checked | Checkpoint bytes | Peak pre-checkpoint WAL bytes | Peak working set (MiB) | Managed MiB (pinned / reader released / watch released) | Handles/FDs after warm-up | Reopen (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: |
| Windows short | 2,049 | 1.41 | 50 | 192 | 204,800 | 989,748 | 120.4 | 70.8 / 70.5 / 70.2 | 172 | 58.2 |
| Windows long | 32,769 | 124.51 | 58 | 224 | 3,252,224 | 16,002,800 | 142.4 | 91.2 / 86.0 / 80.7 | 165-168 | 2,543.0 |
| Fedora WSL2 short | 2,049 | 0.89 | 50 | 192 | 204,800 | 989,748 | 122.6 | 70.9 / 70.6 / 70.3 | 9 | 4.6 |
| Fedora WSL2 long | 32,769 | 120.15 | 570 | 2,272 | 3,252,224 | 16,002,800 | 157.7 | 91.3 / 86.1 / 80.8 | 9 | 124.2 |

All four trials recovered every expected row and version, and every completed checkpoint left zero WAL bytes. Both long trials used 95.4% of the 16 MiB WAL budget before the first measured checkpoint, and checkpoint size stayed flat. Collected managed memory rose by at most 10,664 bytes (Windows) and 42,632 bytes (Fedora WSL2) over the warmed baseline during subsequent write epochs. Releasing both pinned generations reclaimed about 10.5 MiB of managed memory in each long trial without changing storage.

The measured envelope only applies to this schema, two writer partitions, this checkpoint format and these limits. ReactiveDB materializes snapshots in memory; the drill does not establish a general maximum database size or qualify data larger than resident memory. The independent [larger-than-RAM proof](evidence/paged-low-memory/method.txt) uses the separate `ReactiveDB.Paged` package. See the [managed heap exhaustion drill](managed-heap-recovery-drill.md) for controlled exhaustion and [paged checkpoints](paged-checkpoints.md) for storage format limits.

## R25 Windows x64 beta profile

The local candidate tree was `4d98d2f82` (tree-identical snapshot `43f4c81a`), with the beta harness in this change. The machine ran Windows 11 Pro Insider Preview build 26320.10270, with a Core i7-1260P (12 cores, 16 logical), 34,028,564,480 bytes of OS-visible physical memory, the Balanced power plan and an NTFS volume on a Samsung MZVL21T0HCLR NVMe SSD. SDK 11.0.101 published the Windows x64 Native AOT executable in Release with `-warnaserror`. The executable reported .NET 11.0.1. The database and temporary files were local to the workspace volume. Benchmark and drill processes ran separately from the soak.

One attempted beta run under a 128 MiB managed cap completed the first epoch and failed in the second with `OutOfMemoryException` while growing the WAL serialization buffer. The first epoch had 111,165,496 collected managed bytes. The beta profile uses a 256 MiB cap for the current engine with its complete ordered-scan check. The historical two-minute runs used an earlier harness and tree. A 256 MiB trial was stopped after 190 epochs and 812.84 seconds because other builds became active on the host. The longest observed cycle in that trial was 61.56 seconds. Its resource and timing observations do not qualify the isolated workload.

The measured profile has a single embedded owner, one 32,769-row table, two concurrent durable writer partitions, a pinned reader, one active watch and one stalled watch. Each epoch verifies four write pairs, a full ordered read and sixteen canceled watches, and publishes one 4 KiB-page checkpoint after the writers drain. One existing optimistic contender is rejected per pair and the harness resubmits its SQL statement once. Replay checks the final two durable commits after orderly close and reopen, compares every row and verifies delivery of the durable version to a fresh watch. The shared statement budget tracks reservations. Published files and managed snapshots are measured independently of it.

An epoch interval includes durable commit pairs, observation and query checks, a checkpoint and forced garbage collection. Its upper limit covers that composite cycle. The benchmark workload supplies independent operation timings with its own dataset and configuration. Storage accounting uses file lengths at drained boundaries. Peak working set is an OS counter, and collected memory is sampled after checkpoints. Those are absolute measurements for this computer and workload only.

### Candidate soak status

The [hosted one-hour runs](#one-hour-hosted-runs) closed the capacity gate. The two earlier local attempts did not finish. The first 256 MiB attempt was stopped during other builds. Another attempt started after the machine became quiet, then overlapped two external ReactiveDB TUnit runs. It was stopped after 186 epochs and 836.94 seconds. Neither attempt reached the final close, WAL reopen or recovered-watch checks. The [per-epoch samples](evidence/r25/interrupted-capacity.csv) contain both trials, including intervals affected by the other processes. The executable SHA-256 was `966815026E70A132000BDDE086FF4D8F0D203D8C33318E88C4B8229EC4C08B8B`.

| Measurement | Second run through the last quiet-host observation, 156 epochs / 572.52 s |
| --- | ---: |
| Durable write pairs and partition commits during epochs | 624 pairs and 1,248 commits |
| Average mixed-workload throughput | 2.18 commits/s and about 35,716 fixed-row updates/s |
| Composite epoch timing | 7.05 s p95, 7.46 s maximum |
| Collected managed memory | 111,134,896–111,160,312 bytes |
| Sampled post-checkpoint working set | 205,803,520–223,457,280 bytes |
| Configured process GC cap and shared SQL budget | 256 MiB GC cap, 32 MiB shared, 16 MiB per statement |
| Peak shared reservations and amount held at the warm sample | 33,554,432 bytes peak, 0 held |
| Published checkpoint and total after checkpoint | 3,252,224 bytes each |
| Peak pre-checkpoint WAL and total file length at that boundary | 16,002,880 bytes WAL, 19,255,104 bytes combined |
| WAL after each checkpoint | 0 bytes |

The 156 epochs verified all 32,769 live rows on each ordered scan, compared the pinned read and active watch on each pair, and released 2,496 canceled watch waits. Across both interrupted trials the published checkpoint stayed flat and every completed checkpoint emptied the WAL. The longest observed cycle under outside work was 61.56 seconds in the first run and 39.29 seconds in the second. The short quiet-host interval and the independent benchmark results characterize this computer. They do not set a throughput floor or a latency ceiling.

### One-hour hosted runs

The `capacity-hour` job ran the `beta` profile on GitHub-hosted x64 runners for commit `44bd038ab` in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). Both runs reached the final close, WAL reopen, row comparison and recovered-watch checks and printed `PASS`.

| Measurement | Ubuntu 26.04 | Windows 10.0.26100 |
| --- | ---: | ---: |
| Duration | 3,603.79 s | 3,609.59 s |
| Epochs | 2,556 | 899 |
| Committed write pairs | 10,226 | 3,598 |
| Final version | 20,518 | 7,262 |
| Composite epoch p95 / maximum | 1.47 / 1.72 s | 4.11 / 35.44 s |
| Reopen with WAL replay | 81.1 ms | 125.6 ms |
| Peak working set | 252,731,392 bytes | 238,342,144 bytes |
| Published checkpoint | 3,252,224 bytes | 3,252,224 bytes |
| WAL after each checkpoint | 0 bytes | 0 bytes |
| Peak shared SQL reservations | 33,554,432 bytes | 33,554,432 bytes |

Hosted runners are shared virtual machines. The timings describe these two runs and are not service levels.

### End-to-end Release benchmarks

The existing [end-to-end suite](end-to-end-benchmarks.md) ran on the same Windows x64 computer, separately from the soak, using .NET 11.0.1 and BenchmarkDotNet 0.15.8 ShortRun in process. Its independent row counts and checksums passed for all 20 cases at 1,024 and 16,384 orders. The warm data and serial durable write sequence in those fixtures differ from the soak. See the [complete measurement table](evidence/r25/end-to-end-net11.csv) and [correctness manifest](evidence/r25/end-to-end-net11-correctness.json).

| Operation, 16,384 orders | Mean | Iteration p95 | Allocated bytes per operation |
| --- | ---: | ---: | ---: |
| 64 primary-key reads | 9.27 µs | 9.40 µs | 5,968 |
| Four readers, each with 64 primary-key reads | 49.44 µs | 59.26 µs | 25,266 |
| Range read | 4.17 ms | 4.58 ms | 79,279 |
| Full scan | 7.36 ms | 7.70 ms | 689,497 |
| Join and grouped aggregate | 10.53 ms | 12.30 ms | 2,120,186 |
| Durable append, update and delete sequence | 47.72 ms | 53.42 ms | 809,973 |
| Reopen with WAL replay and full scan | 76.27 ms | 89.19 ms | 16,660,191 |

The percentile is calculated across three measured iteration means. Each operation is the composite in the benchmark recipe. These JIT measurements apply to this computer only.
