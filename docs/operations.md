# Operations runbook

New payloads record the embedded time-zone release `2025b` immediately after their commit GUID fields. They use `ReactiveDB/Checkpoint4` and `ReactiveDB/WAL3` or a newer version that the catalog needs: Checkpoint5 and WAL4 for generated columns, Checkpoint6 and WAL5 for named types, Checkpoint7 and WAL6 for SQL tables with a durable identity, which every new SQL table has, Checkpoint8 and WAL7 for quoted names, Checkpoint9 and WAL8 for spatial, vector and collated indexes, and Checkpoint10 and WAL9 for roles. A file of another release opens, and [everything that depends on zone rules is rebuilt](ZoneMetadata.md#files-of-another-release). Supported older payloads remain readable without rewriting them. These payload tags do not change physical framing: legacy digest framing, `RDBPAGE1` and `RDBRX003` remain distinct existing container formats.


This runbook applies to file-backed ReactiveDB. Keep the application build, package version, and source-generated table registrations needed to read each retained backup. Practice on disposable copies, never the only live files. The [durability contract](durability.md) distinguishes abrupt process recovery from machine or power loss.

## Back up and verify

1. **Online:** Capture `database.Current` once. Pass that snapshot and the matching `DatabaseSchema` to `DatabaseBackup.WriteAsync(snapshot, backupPath, schema, cancellationToken)`. Use a new destination; the operation does not overwrite existing files. The standalone checkpoint includes all commits visible to that snapshot and none made after capture. Do not copy a live checkpoint and WAL independently: publication or pruning can race the copy.
2. **Offline:** Quiesce writes, drain in-flight work, dispose every handle, and keep the path offline until copying finishes. Copy the checkpoint and the entire adjacent `<database>.wal` directory, if present, as a unit. Keep names unchanged relative to one another. The `.lock` sidecar is not backup data; do not delete it to force ownership. Do not promote `.tmp` files or remove, rename or reorder WAL segments.
3. Keep the backup on separate storage with restricted access. Record the snapshot version (or the recovered version for an offline copy), package version, capture time, schema registration set and content checksums. Apply retention to verified backup sets, not live files.
4. Verify the resulting copy with `DatabaseIntegrity.CheckAsync(path, schema, cancellationToken)` after closing all handles at that path. It takes an exclusive lease, validates the checkpoint and published journal, replays the journal and checks catalog relations. Open the copy independently and compare the version, expected counts and application invariants. Test an actual restore before counting a backup toward your recovery target.

## Restore and promote

1. Stop writers and preserve the original checkpoint, WAL and incident artifacts before any repair or cleanup. Work from a copy. Failed integrity is a stop condition; it does not mean the database is empty or safe to open for traffic.
2. For a standalone backup, open it for reading and call `DatabaseRestore.RestoreAsync(stream, freshPath, schema, cancellationToken)`. For an offline set, copy the complete pair into a fresh location. Leave space on the destination for staging, publication and subsequent writes. Never overwrite the original or reuse a destination with a checkpoint or WAL from another attempt.
3. Run offline integrity, reopen, compare the recovered version and application invariants with the backup record, and check the acceptable data-loss window. Only then change the application's configured path and resume traffic. Keep the original and the verified backup through the retention window.

## Size storage and schedule checkpoints

Measure checkpoint size, published WAL bytes and segment count, volume free space, and the time needed to checkpoint and reopen at peak load. Measure both file lengths and actual volume space: filesystem allocation, staging and other processes may make those figures differ.

- Use the highest observed WAL growth under representative peak writes, not an idle-period average. Choose a WAL budget that meets the measured reopen-time objective. Set checkpoint cadence shorter than the time for peak writes to fill that budget, allowing for checkpoint runtime and a missed run. Track free space and WAL growth independently so a failing checkpoint cannot go unnoticed.
- Budget for the **old checkpoint + peak WAL + staged replacement checkpoint** to coexist. Add margin for growth, filesystem overhead and concurrent work. Budget backup staging on its destination volume, and budget memory separately: the [backup encoder](stream-backup.md) buffers the checkpoint image. Run an early checkpoint with `CheckpointAsync` while there is still room to stage it; a checkpoint is not an emergency fix for an already-full volume.
- After successful publication, verify that covered WAL segments were pruned and new traffic still succeeds. Newer segments can remain; do not prune any file manually. If space fails to recover, stop writes and investigate instead of repeatedly checkpointing. On Windows x64, the [.NET 10 growth drill](recovery-drill.md) measured a 188-byte old checkpoint, 1,412 bytes across eight WAL segments and a 375-byte replacement checkpoint: 1,975 bytes of combined file lengths before pruning, excluding filesystem overhead. These tiny fixture sizes show how to budget the overlap, not what to provision in production.

## Respond to failures

Pause traffic that writes to the path, wait for or stop the owning process as appropriate, and preserve the pair offline. Verify recovered state from a healthy process before retrying. If acknowledgement was lost, reconcile the operation against recovered application state or an idempotency key before replaying it.

| Signal | Operator action and promotion check |
| --- | --- |
| Disk full or quota reached (`io` on a commit/checkpoint) | Check application-volume free space and quotas separately. Free unrelated space or move the preserved pair to a sufficiently sized volume; never delete live WAL for space. Run integrity, reconcile the last write, retry once, reopen, and check expected contents and post-checkpoint space. |
| Permission denied (`permission_denied`) | Check the service identity's access to the data directory, checkpoint, WAL directory, and sibling staging/rename operations. Restore only the required permissions. Reopen with the service identity, check the last committed version, retry, and verify exactly one additional commit if the first was not applied. |
| Managed OOM (`other` if observed) or a process killed for memory pressure | Take the unhealthy instance out of rotation. Inspect process/GC limits and host memory, then use a healthy instance with measured headroom to check integrity and reconcile the version. Reduce the workload or increase the budget before retrying. Do not assume the failing process can serialize, checkpoint or log reliably. |
| Crash or writer killed | Confirm the owner exited, keep the checkpoint and WAL together, run offline integrity, and reopen. Check acknowledged writes against recovered state and reconcile anything unacknowledged. If the machine or storage failed, follow the durability limitations and use a verified backup when the source cannot be validated. |
| Exclusive lease or lock contention (`IOException` from open/integrity) | Identify and coordinate with the owner, drain it, dispose its handle and retry with a bounded wait. Never bypass the lease or delete the sidecar to open concurrently. On retry, verify the expected version and rows. |
| Corruption or unknown format (`InvalidDataException`) | Stop promotion and keep the original files unchanged. Verify the opening package and schema against the backup record. If the format is supported but the check still fails, attempt restore from an independently verified backup to a fresh path. Do not skip a broken segment, attempt a downgrade or treat partial data as success. |
| Missing typed registration or canceled maintenance | Supply the exact source-generated registrations, or resolve cancellation and retry with a live token. Check that the prior version is intact before retrying; cancellation before publication is not evidence that a different operation was canceled or rolled back. |

## Upgrade and roll back

1. Record the starting application/package versions, checkpoint format, snapshot version and application invariants. Stop writes, retain the old application and registrations, take a standalone backup, and preserve a separate offline checkpoint/WAL pair for rollback.
2. On a rehearsal copy, run integrity with the candidate build and reopen without rewriting. Compare the version and invariants. Rehearse any intended writes and checkpointing only on that copy, close it, reopen, and verify again.
3. Preserve a rollback copy and upgrade every reader before allowing the first write. A new journal segment alone introduces WAL3 or later even if the physical checkpoint stays unchanged. The supported fixtures include legacy digest-framed JSON, `ReactiveDB/Checkpoint2` with `ReactiveDB/WAL1`, and the opt-in `RDBPAGE1` migration (`CheckpointPagedAsync`). `RDBRX003` (`CheckpointFormat3Async`) is a separate opt-in format. Do not enable either migration until every reader and recovery tool in the deployment is qualified for it. Current readers reject unsupported future formats; old readers may report a newer format as corrupt. Never rely on automatic conversion or fall back to a newly created empty database.
4. Cut over only after rehearsal. To roll back after a migration, stop writers and reopen the unchanged **pre-migration pair** using the old build in a fresh location. Verify the captured version before traffic returns. This does **not** recover post-cutover writes; track those separately and decide whether to reconcile them before rollback. Never pair an old checkpoint with a newer WAL or reopen migrated bytes with the old writer. The [pinned release drill](legacy-persistence-fixtures.md#released-package-rollback-acceptance) checks the preserved pair with `0.1.0-alpha.1` and separately checks reads of `RDBPAGE1` and `RDBRX003` copies. Qualify other data and formats separately.

## Diagnose without collecting contents

Collect the `ReactiveDB.Query` and `ReactiveDB.Persistence` meters through your .NET metrics collector. Choose duration histogram boundaries around your application latency objective (for example 0.1, 0.25, 0.5 and 1 second for a 250 ms budget). Compare the fraction going over your budget and the upper latency percentiles from `reactivedb.query.duration`, split by `outcome`. Use `reactivedb.query.executions` for volume and `reactivedb.query.rows` for result-size trends in the same window. Increased `disposed` can mean early enumeration exit, not a failed query. Duration includes time spent consuming the async enumeration; it is not just engine CPU time.

The query meter cannot identify individual SQL statements or pair a particular latency sample with its row sample. To identify a slow application query family, time its full enumeration at its call site and group by a fixed, developer-assigned operation name (for example `list_orders`). Use an allowlist; never use raw SQL, SQL hashes, parameters, user identifiers or row values as metric labels. Compare its histogram to the aggregate to distinguish workload shifts from engine-wide regressions.

Alert on `reactivedb.persistence.failure_reasons` by `operation` and `reason`; correlate with `reactivedb.persistence.duration`, free space, quota, process health and checkpoint age. `io` is not uniquely ENOSPC. The [persistence](persistence-metrics.md) and [query](query-metrics.md) metric contracts list the bounded labels. ReactiveDB's meters do not emit SQL, parameters, rows, paths or exceptions, and they do not produce failure logs or diagnostic exceptions. Application-facing exceptions intentionally propagate unchanged and can contain sensitive data. Log a fixed incident category and operation in shared telemetry, not raw exception messages or stacks. Keep any raw evidence in restricted storage. For a support request, write the [diagnostic bundle](ShellAndDiagnostics.md#diagnostic-bundle), which has counters, settings and log events only.

## Automated drill coverage

The [verification matrix](../.github/workflows/verify.yml) runs on .NET 10 and 11. The pull-request drill steps use only disposable data and fail on any unexpected result.

| Procedure | Automated evidence |
| --- | --- |
| Online backup, offline pair, integrity, restore, overwrite refusal, corruption, lease contention, missing registration, cancellation and WAL pruning | [Recovery drill](recovery-drill.md) and [concurrent snapshot backup test](../tests/ReactiveDB.Tests/SnapshotBackupTests.cs), Windows/Linux/macOS; the drill's permission-denial case runs only as an unprivileged user on Linux |
| Process interruption and acknowledgement | [Abrupt writer drill](abrupt-writer-recovery.md), Windows/Linux/macOS |
| Eleven faults with reopen in each checkpoint format and content comparison | [Operational drill matrix](operational-drills.md), Windows/Linux/macOS |
| Bounded managed allocation failure | [Managed heap drill](managed-heap-recovery-drill.md), Windows/Linux/macOS |
| Actual ENOSPC during commit and checkpoint | [Private 1 MiB tmpfs drill](disk-full-recovery-drill.md), hosted Linux |
| Migration, interrupted migration, forward rejection and rollback | [Legacy fixture tests and pinned Native AOT release drill](legacy-persistence-fixtures.md), Windows/Linux/macOS; the latter restores the pinned GitHub core asset and NuGet.org dependencies |
| Query and persistence metric privacy | [Query](../tests/ReactiveDB.Tests/QueryMetricsTests.cs) and [persistence](../tests/ReactiveDB.Tests/PersistenceMetricsTests.cs) TUnit tests, Windows/Linux/macOS |
