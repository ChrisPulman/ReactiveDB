# Recovery drill

From the repository root with a .NET 11 SDK, run:

```sh
dotnet run scripts/RecoveryDrill.cs -p:TargetFramework=net10.0
dotnet run scripts/RecoveryDrill.cs -p:TargetFramework=net11.0
```

The executable uses only a unique temporary directory and accepts no paths. It writes a checkpoint, commits a later journal transaction, takes a standalone backup from the committed snapshot, closes the writer, checks integrity, and reopens the source to replay the journal. It restores the backup through `DatabaseRestore.RestoreAsync` to a fresh location and checks every row and column. It also proves that restoring over an existing destination fails and leaves its content intact. It prints physical file sizes in bytes, including journal segments and lock sidecars. These are disk file lengths, not logical row sizes or allocated filesystem blocks.

Success prints `PASS` and exits zero; any verification failure exits nonzero. The final cleanup removes only the directory created by that run, including on failure. A cleanup error also fails the process. This is a repeatable API recovery exercise, not an abrupt process or power loss simulation.

The same command exercises a damaged backup digest with an in-memory copy. Restore must report `InvalidDataException`, leave no destination checkpoint, journal, or staging file, and preserve the source's two committed rows. The destination's `.lock` sidecar may remain. Retrying at the same path with the untouched backup must succeed, and reopening it must recover both rows.

## Operational recovery

1. Capture an immutable committed `DatabaseFile.Current` and pass it with the matching `DatabaseSchema` to `DatabaseBackup.WriteAsync`. Store the standalone backup separately from the live volume and record its capture time and version. A backup excludes commits made after the captured snapshot.
2. Stop all writers and dispose file handles before `DatabaseIntegrity.CheckAsync`. It acquires an exclusive lease, checks the checkpoint, replays published journal segments, and validates catalog relations. Keep the checkpoint and its adjacent `.wal` directory together for journal recovery. Do not manually remove or reorder journal segments.
3. Preserve a forensic copy before troubleshooting a damaged database. Failed integrity is a stop condition: retain the original artifacts and diagnostic exception. Do not overwrite the only copy or treat a failed check as success.
4. Open a known backup as a read stream and call `DatabaseRestore.RestoreAsync` with a fresh destination and matching schema registrations. Existing checkpoint or journal destinations are rejected. Check available space for both staging and published files; the drill reports file lengths to help estimate needs.
5. Run integrity on the restored location, reopen it, and compare complete application content and expected version before redirecting application traffic. Keep the original until application verification and retention requirements are satisfied.

On permission, lock, capacity, cancellation, or checksum errors, stop promotion, preserve the backup and original files, resolve the cause, and retry into another fresh location. The drill's disposable data is intentionally cleaned; production incident evidence should be retained separately.
