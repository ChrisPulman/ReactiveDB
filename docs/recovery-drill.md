# Recovery drill

From the repository root with a .NET 11 SDK, run:

```sh
dotnet run scripts/RecoveryDrill.cs -p:TargetFramework=net10.0
dotnet run scripts/RecoveryDrill.cs -p:TargetFramework=net11.0
```

The executable uses only a unique temporary directory and accepts no paths. It writes a checkpoint, commits a later journal transaction, takes a standalone backup from the committed snapshot, closes the writer, checks integrity, and reopens the source to replay the journal. It restores the backup through `DatabaseRestore.RestoreAsync` to a fresh location and checks every row and column. It also proves that restoring over an existing destination fails and leaves its content intact. It prints physical file sizes in bytes, including journal segments and lock sidecars. These are disk file lengths, not logical row sizes or allocated filesystem blocks.

The pull-request verification matrix runs the drill on both frameworks. Success prints `PASS` and exits zero; any verification failure exits nonzero. The final cleanup removes only the directory created by that run, including on failure. A cleanup error also fails the process. This is a repeatable API recovery exercise, not an abrupt process or power loss simulation. For operator procedures and the full drill matrix, see the [operations runbook](operations.md).

The same command exercises concurrent ownership and a damaged backup digest. While the writer is open, the offline integrity check must fail with `IOException` and leave both committed rows visible to the writer. Retry after closing the writer must succeed. Restore from an in-memory copy with a damaged digest must report `InvalidDataException`, leave no destination checkpoint, journal, or staging file, and preserve the source's two committed rows. The destination's `.lock` sidecar may remain. Retrying at the same path with the untouched backup must succeed, and reopening it must recover both rows.

It also copies the valid source checkpoint and WAL into a separate disposable damaged database, truncates one byte from the published journal segment, and runs integrity checking. The check must fail with `InvalidDataException` while leaving both corrupted-copy files byte-for-byte unchanged for forensic inspection. The clean source remains intact and reopens normally. This is a corruption-handling drill, not a process-termination or power-loss test.

Before damaging the copy, the drill verifies that the offline checkpoint/WAL pair recovers both rows. On the restored database it writes eight additional commits, observes the WAL segments grow without replacing the checkpoint, then checkpoints. It reports the old checkpoint, total published WAL and replacement checkpoint lengths, checks that the covered WAL was pruned, and checks the recovered version and all rows.

A separate typed checkpoint starts with one committed row. Opening it without its source-generated schema registration must fail with `InvalidOperationException` and leave the checkpoint bytes unchanged, with no journal or staging file. The `.lock` sidecar may remain. Retrying with the registration must recover the same version and row.

The typed fixture then requests cancellation from its row serializer during `CheckpointPagedAsync`. The operation must report `OperationCanceledException`, preserve the original checkpoint bytes, leave no journal or staging file, and reopen at the same version with the same committed row. This exercises cancellation before publication, not interruption during or after publication.

On Linux, run as an unprivileged user on a filesystem that enforces Unix permissions on the temporary directory. The drill temporarily removes write permission from the disposable source's journal directory. The next commit must report `UnauthorizedAccessException`, leave the current snapshot and published bytes unchanged, and leave no staging file. The drill restores the original mode, reopens at the old version, retries the write, and verifies that a second reopen recovers exactly one additional commit. This permission case does not run on Windows or macOS.

## Operational recovery

Follow the [backup and recovery procedures](operations.md#back-up-and-verify) and [incident steps](operations.md#respond-to-failures) for real data. The drill's disposable data is intentionally cleaned; production incident evidence should be retained separately.

## Upgrade rehearsal

Follow the [upgrade and rollback procedure](operations.md#upgrade-and-roll-back) and verify it against the [released storage fixture](legacy-persistence-fixtures.md#released-package-rollback-acceptance).
