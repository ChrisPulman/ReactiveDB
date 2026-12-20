# Sustained storage capacity

The Native AOT soak tests **fixed live data under repeated durable writes**. It complements the [append capacity workload](capacity-workload.md), whose table grows with every commit, and the [pinned snapshot drill](pinned-snapshot-drill.md), which isolates individual snapshot lifetimes. It uses `CheckpointPagedAsync` (4 KiB pages); the generation-3 allocated checkpoint scale drill is separate.

## Reproduce

Publish from the repository root with .NET 11 SDK, targeting either `net10.0` or `net11.0`. Use an output directory outside the checkout.

```sh
dotnet publish scripts/CapacitySoak -c Release -f net11.0 --use-current-runtime -warnaserror -o "$out"
"$out/CapacitySoak"
DOTNET_GCHeapHardLimit=8000000 "$out/CapacitySoak" long
```

On Windows, run `CapacitySoak.exe`, setting `$env:DOTNET_GCHeapHardLimit = '8000000'` before the long run. The value is hexadecimal; the native child verifies that the GC sees exactly 128 MiB. The limit covers the managed GC heap, not total process RSS. Both profiles use an isolated database under the OS temporary directory, removed after the run. The short profile is exercised by the [Verify ReactiveDB workflow](../.github/workflows/verify.yml) on hosted Ubuntu and Windows for both target frameworks. Every run prints platform metadata, a resource series and either a final `PASS` line or a failing invariant.

## Workload and bounds

The short profile seeds 2,049 rows and runs 12 measured epochs. Long mode seeds 32,769 rows and runs at least 12 epochs and two minutes under the managed heap cap. The data consists of consecutive `BIGINT` keys, a fixed-width revision and a distinct 73-byte ASCII payload per key. There are no nulls, duplicates or skew. Both row counts leave a one-row tail after the 512-row seed batches, and the checkpoint spans multiple 4 KiB pages. The temporary store is freshly created; no cold-cache or hardware flush claims are made. The built-in 15-minute cancellation deadline bounds unexpected waits.

Two concurrent writers start from the same version, each rewriting half of the keys. The optimistic loser must retry. Each epoch performs four such pairs while a reader queries its original snapshot, an active watch drains committed versions, and a second watch stays suspended on a distinct generation. Sixteen short-lived watches per epoch start a pending wait, then cancel and dispose before the next commit. The drill checks that cancelled waits and previously measured, superseded generations are collectable while the two intentional pins remain live.

After each write epoch, the writers drain before checkpointing so the storage sample has no enumeration races. Each cycle also checks every row in key order. This exercises both point lookups and ordered scans before the baseline is captured and throughout the measured workload. The two paths can initialize different query machinery. The historical trials below predate the per-cycle ordered check. The WAL may contain at most ten segments (eight from the epoch plus two for initial setup) and 16 MiB before a checkpoint, and must be empty afterwards. Total on-disk file length must equal the checkpoint plus its lease sidecar, with no staging files left over. After two warm-up cycles the checkpoint and total lengths must stay exactly flat. At the same boundaries the collected managed heap may grow at most 8 MiB, working set at most 96 MiB, and Windows process handles or Linux open file descriptors at most 16 over the warm baseline. These are regression budgets for this profile, not service levels or engine maxima.

The report shows steady-state resource samples after checkpoint and forced collection, and the operating system's peak working set for the whole run. Checkpoint/WAL numbers are file lengths, not allocated blocks. The tests do not measure write-time storage peaks, device amplification or independent latency percentiles. The test scans the original pinned snapshot, the stalled watch snapshot and the latest version against every expected key, revision and payload. It releases the reader first and the stalled watch second, verifies both old generations become collectable, then commits another pair. Graceful reopen must recover that pair from the WAL and deliver the recovered version to a new watch.

## Measured capacity

Native AOT `net11.0` runs on 2026-12-19 used an Intel Core i7-12650H (16 logical CPUs) under Windows' High performance power plan, including Fedora 45 under WSL2. The Windows SDK is 11.0.100; Fedora used 11.0.100-rc.3.26522.148 and Linux-native `/tmp`. Other work ran on the same machine, so the timings are not controlled platform comparisons.

| Platform and profile | Rows | Last epoch (s) | Committed write pairs | Canceled waits checked | Checkpoint bytes | Peak pre-checkpoint WAL bytes | Peak working set (MiB) | Managed MiB (pinned / reader released / watch released) | Handles/FDs after warm-up | Reopen (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: |
| Windows short | 2,049 | 1.41 | 50 | 192 | 204,800 | 989,748 | 120.4 | 70.8 / 70.5 / 70.2 | 172 | 58.2 |
| Windows long | 32,769 | 124.51 | 58 | 224 | 3,252,224 | 16,002,800 | 142.4 | 91.2 / 86.0 / 80.7 | 165-168 | 2,543.0 |
| Fedora WSL2 short | 2,049 | 0.89 | 50 | 192 | 204,800 | 989,748 | 122.6 | 70.9 / 70.6 / 70.3 | 9 | 4.6 |
| Fedora WSL2 long | 32,769 | 120.15 | 570 | 2,272 | 3,252,224 | 16,002,800 | 157.7 | 91.3 / 86.1 / 80.8 | 9 | 124.2 |

All four trials recovered every expected row and version, and every completed checkpoint left zero WAL bytes. Both long trials used 95.4% of the 16 MiB WAL budget before the first measured checkpoint, and checkpoint size stayed flat. Collected managed memory rose by at most 10,664 bytes (Windows) and 42,632 bytes (Fedora WSL2) over the warmed baseline during subsequent write epochs. Releasing both pinned generations reclaimed about 10.5 MiB of managed memory in each long trial without changing storage.

The measured envelope only applies to this schema, two writer partitions, this checkpoint format and these limits. ReactiveDB materializes snapshots in memory; the drill does not establish a general maximum database size or qualify data larger than resident memory. See the [managed heap exhaustion drill](managed-heap-recovery-drill.md) for controlled exhaustion and [paged checkpoints](paged-checkpoints.md) for storage format limits.
