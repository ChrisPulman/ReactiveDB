# Recovery drill

From the repository root with a .NET 11 SDK, run:

```sh
dotnet run scripts/RecoveryDrill.cs -p:TargetFramework=net10.0
dotnet run scripts/RecoveryDrill.cs -p:TargetFramework=net11.0
```

The executable uses only a unique temporary directory and accepts no paths. It writes a checkpoint, commits a later journal transaction, takes a standalone backup from the committed snapshot, closes the writer, checks integrity, and reopens the source to replay the journal. It restores the backup through `DatabaseRestore.RestoreAsync` to a fresh location and checks every row and column. It also proves that restoring over an existing destination fails and leaves its content intact. It prints physical file sizes in bytes, including journal segments and lock sidecars. These are disk file lengths, not logical row sizes or allocated filesystem blocks.

The pull-request verification matrix runs the drill on both frameworks. Success prints `PASS` and exits zero; any verification failure exits nonzero. The final cleanup removes only the directory created by that run, including on failure. A cleanup error also fails the process. This is a repeatable API recovery exercise, not an abrupt process or power loss simulation.

The same command exercises concurrent ownership and a damaged backup digest. While the writer is open, the offline integrity check must fail with `IOException` and leave both committed rows visible to the writer. Retry after closing the writer must succeed. Restore from an in-memory copy with a damaged digest must report `InvalidDataException`, leave no destination checkpoint, journal, or staging file, and preserve the source's two committed rows. The destination's `.lock` sidecar may remain. Retrying at the same path with the untouched backup must succeed, and reopening it must recover both rows.

It also copies the valid source checkpoint and WAL into a separate disposable damaged database, truncates one byte from the published journal segment, and runs integrity checking. The check must fail with `InvalidDataException` while leaving both corrupted-copy files byte-for-byte unchanged for forensic inspection. The clean source remains intact and reopens normally. This is a corruption-handling drill, not a process-termination or power-loss test.

A separate typed checkpoint starts with one committed row. Opening it without its source-generated schema registration must fail with `InvalidOperationException` and leave the checkpoint bytes unchanged, with no journal or staging file. The `.lock` sidecar may remain. Retrying with the registration must recover the same version and row.

The typed fixture then requests cancellation from its row serializer during `CheckpointPagedAsync`. The operation must report `OperationCanceledException`, preserve the original checkpoint bytes, leave no journal or staging file, and reopen at the same version with the same committed row. This exercises cancellation before publication, not interruption during or after publication.

On Linux, run as an unprivileged user on a filesystem that enforces Unix permissions on the temporary directory. The drill temporarily removes write permission from the disposable source's journal directory. The next commit must report `UnauthorizedAccessException`, leave the current snapshot and published bytes unchanged, and leave no staging file. The drill restores the original mode, reopens at the old version, retries the write, and verifies that a second reopen recovers exactly one additional commit. This permission case does not run on Windows or macOS.

## Operational recovery

1. Capture an immutable committed `DatabaseFile.Current` and pass it with the matching `DatabaseSchema` to `DatabaseBackup.WriteAsync`. Store the standalone backup separately from the live volume and record its capture time and version. A backup excludes commits made after the captured snapshot.
2. Stop all writers and dispose file handles before `DatabaseIntegrity.CheckAsync`. It acquires an exclusive lease, checks the checkpoint, replays published journal segments, and validates catalog relations. Keep the checkpoint and its adjacent `.wal` directory together for journal recovery. Do not manually remove or reorder journal segments.
3. Preserve a forensic copy before troubleshooting a damaged database. Failed integrity is a stop condition: retain the original artifacts and diagnostic exception. Do not overwrite the only copy or treat a failed check as success.
4. Open a known backup as a read stream and call `DatabaseRestore.RestoreAsync` with a fresh destination and matching schema registrations. Existing checkpoint or journal destinations are rejected. Check available space for both staging and published files; the drill reports file lengths to help estimate needs.
5. Run integrity on the restored location, reopen it, and compare complete application content and expected version before redirecting application traffic. Keep the original until application verification and retention requirements are satisfied.

On permission, lock, capacity, cancellation, or checksum errors, stop promotion, preserve the backup and original files, resolve the cause, and retry into another fresh location. The drill's disposable data is intentionally cleaned; production incident evidence should be retained separately.

## Upgrade rehearsal

1. Stop writes. Record the current package version, database version and commit ID, and take a standalone backup. Close all handles, then preserve an offline copy of the checkpoint **and** its adjacent `.wal` directory. Do not copy the checkpoint alone if committed journal segments exist.
2. With the candidate package and matching schema registrations, run integrity and reopen the offline copy. Compare version, commit ID and application-level invariants with the source. Rehearse required writes and checkpointing only on the copy, then close, reopen and verify again. The [legacy fixtures](legacy-persistence-fixtures.md) demonstrate specific readable formats, not a blanket downgrade guarantee.
3. Keep the original artifacts and the old package through the rollback window. Reopening the preserved pair with the old package returns to its captured commit; it does not recover writes made after cutover. Do not pair an old checkpoint with a newer journal or assume an older package reads a checkpoint written by a newer one. In particular, do not enable `CheckpointPagedAsync` or `CheckpointFormat3Async` as part of a routine package upgrade unless its readers are qualified separately. The [released package rollback acceptance](legacy-persistence-fixtures.md#released-package-rollback-acceptance) shows that `0.0.1-alpha.1` refuses an `RDBPAGE1` checkpoint and that only the preserved original pair rolls back.

Allow space on the live volume for the existing checkpoint, journal segments and a staged replacement checkpoint at the same time. Track their file lengths and volume free space; a successful checkpoint can prune covered segments, but should not be used as an emergency response after free space is exhausted. For triage, correlate [query metrics](query-metrics.md) and [persistence metrics](persistence-metrics.md) with the incident window without collecting SQL text or row values.
