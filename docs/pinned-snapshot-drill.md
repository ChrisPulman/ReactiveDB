# Pinned snapshot and stalled watch drill

From the repository root with a .NET 11 SDK, run:

```sh
dotnet run -c Release scripts/PinnedSnapshotDrill.cs -p:TargetFramework=net10.0 -- 20000 25
dotnet run -c Release scripts/PinnedSnapshotDrill.cs -p:TargetFramework=net11.0 -- 20000 25
```

The mandatory arguments are a row count (2–200,000) and a rewrite round count (1–500). The drill is deterministic: it uses no timers, and its duration depends only on these bounds and the machine. It uses a unique temporary directory and deletes it on completion or failure.

## Procedure

1. Create a `BIGINT PRIMARY KEY` table with a `VARCHAR` payload, insert the requested rows in batches of 1,000 with distinct payloads of about 70 characters prefixed `r0-`, and checkpoint.
2. Pin `DatabaseFile.Current` (version *P*).
3. Update row 1, then start `WatchAsync`, consume its first item (version *P* + 1), and stop pulling. The enumerator remains suspended and undisposed.
4. For each round *r*, rewrite every row with a distinct `r<r>-` payload in one transaction, checkpoint, and record forced-collection managed memory and file lengths. Every round must leave zero journal segments.
5. Check that every intermediate round version except the latest was garbage-collected while the pin and stalled watch were still held.
6. Verify that the pinned snapshot still returns all original rows and the key sum, and that the stalled watch item still returns the row 1 update over the original rows. Verify the latest snapshot contains only the final rewrite, then record managed memory with both pins held.
7. Resume the watch once. It must yield the latest committed version, skipping every intermediate version.
8. Dispose the watch, drop the pin, and verify through weak references that both retained snapshots are collected. Record managed memory and checkpoint again.
9. Reopen the file and verify all rows, the final payload prefix, the key sum, and the version.

Any failed check is printed to standard error and the process exits with status 1. Status 2 indicates invalid arguments.

## Output

One JSON object contains `Summary`, per-round `Rounds` series, and `Failures`. Managed memory is `GC.GetTotalMemory(true)` after two forced, blocking, compacting full collections. It excludes native memory and the process working set. Storage values are file lengths, including the `.lock` sidecar, not allocated blocks.

- `managedBytesRetainedByPins` is the difference between `managedBytesWhilePinned` and `managedBytesAfterRelease`. Both are measured after the same queries, so first-use caches do not affect the difference.
- `intermediateVersionsCollectedWhilePinned` must equal `intermediateVersions`.
- `versionsSkippedByStalledWatch` counts versions committed while the watch was stalled that it never yielded.
- `Rounds.managedBytesWhilePinned` is measured after each round's checkpoint. Its spread shows whether retention grows with the number of versions committed while pinned.

## Findings

Snapshots are immutable in-memory objects. A checkpoint writes the latest committed version and prunes journal segments it covers; it does not consider older snapshots held by callers. `WatchAsync` is pull-based: a suspended enumerator holds only the last snapshot it yielded, and on resumption it reads the latest version. The drill confirms that, in this implementation:

- A pinned snapshot or stalled watch does not prevent checkpoint journal pruning or cause file growth.
- Retention is limited to the managed memory of the versions the caller holds. It does not grow with later commits, and intermediate versions are collected.
- Releasing the pin and disposing the watch makes both snapshots collectable.

The following trials ran on 2026-12-18 on a Windows machine with 16 logical processors, .NET SDK 11.0.100, and a Release build. Every trial passed every check.

| Measure | net10.0, 20,000 × 25 | net11.0, 20,000 × 25 | net11.0, 100,000 × 10 |
| --- | ---: | ---: | ---: |
| Intermediate versions collected while pinned | 24 of 24 | 24 of 24 | 9 of 9 |
| Versions skipped by the stalled watch | 24 | 24 | 9 |
| Journal segments after every round's checkpoint | 0 | 0 | 0 |
| Managed bytes per round while pinned (min–max) | 73,392,736–73,491,640 | 71,133,320–71,223,592 | 121,691,704–122,420,704 |
| Managed bytes retained by pins | 6,073,952 | 6,082,320 | 30,402,520 |
| Retained bytes per row | 304 | 304 | 304 |
| `.dbrx` bytes, first and last round | 1,697,945 / 1,717,945 | 1,697,945 / 1,717,945 | 8,577,949 / 8,677,949 |
| Storage bytes while pinned / after release | 1,717,945 / 1,717,945 | 1,717,945 / 1,717,945 | 8,677,949 / 8,677,949 |
| Wall time including build (s) | 102 | 142 | 156 |

The `.dbrx` steps occur when the round number gains a digit (round 10), lengthening each payload by one byte. For example, 20,000 rows add exactly 20,000 bytes. The largest within-run spread of per-round managed memory was 0.6% (100,000-row run, final round). The two pins share all rows except row 1, so retention corresponds to approximately one complete version of this table: about 304 managed bytes per row, linear across 20,000 and 100,000 rows.

## Relation to the sustained capacity workload

The [sustained capacity workload](capacity-workload.md) (`scripts/capacity.cs`, sampling added in #542) cannot detect pinning. Its watch consumer reads each notification immediately. Its reader takes a fresh `file.Current` every 10 milliseconds and drops it after one `COUNT(*)`. No snapshot outlives one read, and no subscriber stalls. Its sampled trials report managed memory and `.dbrx` growth, but every write is an insert into an unbounded table. That growth therefore reflects the live row set and cannot be separated from retention by held snapshots.

This drill isolates that question. It keeps the row count fixed, rewrites every row so each version differs from the pinned one, and forces collections so retained versions are measurable. The 304 bytes per row applies only to this drill's schema. It must not be used to interpret the capacity workload's `BIGINT`-only figures. Together, the two exercises still do not cover long-lived pins or stalled subscribers under concurrent writers, which BUILD-04 requires.

`WatchAsync` yields `Current`, then awaits that snapshot's `Changed` task and reads `Current` again. A suspended enumerator therefore holds the one snapshot it last yielded. Collection of every intermediate version while that snapshot was held shows that an older version does not keep newer versions reachable.

## Limitations

- Measurements cover only this schema, payload size and single-writer sequence. They do not establish a supported capacity, a memory limit, or a service level.
- Memory figures are managed heap after forced collection, not working set or native memory. Forced collections make the figures repeatable but do not reflect normal GC behavior.
- Weak-reference checks depend on the runtime not extending local lifetimes. The drill keeps retained references in fields of a dedicated object, and the trials above were Release builds; Debug builds have not been qualified.
- The drill measures one pin and one stalled watch. Many concurrent pinned snapshots retain memory in proportion to how much each version differs from the others; this was not measured.
- Concurrent writers, readers under load, process kill, power loss and resource exhaustion are outside this drill. See the [sustained capacity workload](capacity-workload.md) and [recovery drill](recovery-drill.md).
- The drill is not part of CI.
