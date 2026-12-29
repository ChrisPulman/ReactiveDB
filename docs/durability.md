# Persistence durability contract

This page defines when a file-backed `DatabaseFile` write is durably acknowledged, the stable-storage protocol behind that acknowledgement, and the platform guarantees and limits. The machine-interruption evidence is in [power-loss-experiment.md](power-loss-experiment.md); the hosted process-kill drill is described under [Process-kill drill](#process-kill-drill). The earlier probes are in [linux-publication-barriers.md](linux-publication-barriers.md) and [windows-publication-barriers.md](windows-publication-barriers.md).

## Acknowledgement contract

A successful return from `WriteAsync`, from a SQL statement that commits through it, or from `CheckpointAsync`, `CheckpointPagedAsync` or `CheckpointFormat3Async`, is a **durable acknowledgement**. When the call returns:

1. The complete commit (or checkpoint) file was written, then forced to stable storage by a file barrier on a separately opened handle.
2. It was published by a same-directory rename.
3. The directory containing the new name was forced to stable storage by a directory barrier.
4. Only then did the in-memory snapshot advance and the call return.

The barriers run by default. No option turns them off, and there is no public durability-policy API. The strict, buffered and volatile policy names in the technical specification still need API approval.

A write that has not returned is not acknowledged. After power loss it may be absent, or recovered once as a complete commit. It is never recovered partially or twice. Recovery always yields a prefix of the commit history that includes every acknowledged commit.

### Stable-storage protocol

| Step | Commit (`WriteAsync`) | Checkpoint replacement |
| --- | --- | --- |
| Stage | Write `version.commit` content to a unique sibling with `FileOptions.WriteThrough`, then `FlushAsync`. | Write the snapshot to a unique sibling of the checkpoint the same way. |
| File barrier | Reopen the staged file and force it to stable storage. A failure throws before publication; nothing was published, and the handle remains usable. | Same. |
| Journal barrier | Once per handle, before the first journal segment is published: force the `.wal` directory and its parent directory, so the journal directory itself survives. | Not applicable. |
| Publish | Rename without overwrite into `<database>.wal`. | Rename over the checkpoint. |
| Namespace barrier | Force the `.wal` directory (or, for the first commit of a new database, the database directory). | Force the database directory. |
| Prune | Not applicable. | Only after the checkpoint's namespace barrier succeeds, delete covered journal segments, then force the `.wal` directory. |

`CheckpointFormat3Async` on a file that already uses the allocated `RDBRX003` layout publishes in place instead of by rename. It writes new data pages only to pages free in the active allocation map, never over pages the active or retained prior generation references, then forces the file to stable storage. Only then does it write the inactive superblock slot and force the file again. A final file barrier on a separately opened handle confirms the publication before the WAL is pruned through the previous generation. No directory barrier is needed because the file keeps its name. The first format 3 checkpoint, or one that replaces another layout, uses the rename protocol above.

### Indeterminate outcomes

A barrier failure **after** the rename leaves the outcome indeterminate: the new name may or may not survive power loss. ReactiveDB then:

- throws an `IOException` that names the operation and version and wraps the platform error, and does not report success;
- does not retry the barrier, because a retried `fsync` after a failure can report success without the data being written;
- leaves the in-memory snapshot unchanged and fails every later write or checkpoint on that handle until the database is disposed and reopened, at which point recovery decides from what is on disk;
- never prunes journal segments unless the replacing checkpoint's directory barrier succeeded. If pruning's own barrier fails, the checkpoint is durable, deleted segments may reappear after a crash, and recovery ignores segments already covered by the checkpoint.

A barrier failure **before** the rename deletes the staged file and throws; nothing was published.

For an in-place format 3 checkpoint, the superblock write takes the place of the rename. A failure before it starts leaves the active superblock unchanged. A failure once it starts, including the confirming file barrier, is indeterminate in the same way: the handle refuses further writes and journal segments are kept.

## Platform guarantees and limitations

| Platform | File barrier | Directory barrier | Evidence |
| --- | --- | --- | --- |
| Linux | `fsync(2)` on a descriptor opened `O_RDONLY \| O_CLOEXEC` | `fsync(2)` on the directory. Every failure is fatal. | QEMU/KVM power-cut and crash-state experiments on ext4 and XFS ([power-loss-experiment.md](power-loss-experiment.md)). |
| macOS | `fcntl(F_FULLFSYNC)`, which also asks the drive to flush its cache | `fcntl(F_FULLFSYNC)` on the directory. Every failure is fatal. | Unit tests and CI only; no machine interruption. |
| Windows | `FlushFileBuffers` on a handle opened with `GENERIC_WRITE` and `FILE_FLAG_BACKUP_SEMANTICS` | `FlushFileBuffers` on a directory handle opened with `CreateFileW`, `GENERIC_WRITE`, `OPEN_EXISTING` and `FILE_FLAG_BACKUP_SEMANTICS`. Fails closed: if the directory cannot be opened or flushed (for example `ERROR_ACCESS_DENIED`, `ERROR_INVALID_FUNCTION` or `ERROR_NOT_SUPPORTED`), the operation throws. Nothing is skipped. | Unit tests against real NTFS directories, CI, the [Windows probe](windows-publication-barriers.md) and the process-kill drill; no machine interruption. Windows documents no directory durability guarantee for same-volume renames; NTFS journals the rename, and the directory flush forces that journal. |

The calls are blittable `LibraryImport` P/Invokes and are Native AOT-compatible. Each OS uses only its own bindings. Every barrier is attempted exactly once; a failed barrier is reported and never retried.

### Other durable publications

`DatabaseBackup.WriteAsync`, `DatabaseRestore.RestoreAsync`, `Parquet.ExportAsync` (to a path) and `TableStorage.SaveAsync` use the same protocol: stage beside the destination, file barrier, same-directory rename, directory barrier. A successful return is a durable acknowledgement of that file. A barrier failure after the rename throws an `IOException` that marks the outcome as indeterminate. The QEMU harness power-cuts backup and restore with commits; the process-kill drill covers all four.

### Limits of recovery

- If the newest journal segments are deleted, the database opens at an earlier valid version. The remaining files do not show that commits are missing.
- If the checkpoint is deleted and only an empty journal directory remains, the database opens as a new empty database. An interrupted first commit leaves the same state.
- A process that is killed while it writes can leave `.tmp` files beside the database. Recovery ignores their content, and the next successful open removes them. It removes only files with an exact generated name for this database that no process has open: `<database>.<guid>.tmp`, `<database>.wal/<version>.wal.<guid>.tmp` and, when the database exists, `<database>.<guid>.backup.tmp`. A failed open and `DatabaseIntegrity.CheckAsync` remove nothing. A `TableStorage` or export file that was staged beside another destination stays.

### Assumptions

The contract holds only when the storage stack below ReactiveDB keeps the promises that each barrier relies on:

| Assumption | Why it matters | When it does not hold |
| --- | --- | --- |
| A completed flush is durable. | Every barrier treats a successful `fsync`, `F_FULLFSYNC` or `FlushFileBuffers` as "on stable media". | Drives or RAID controllers whose firmware acknowledges a flush while data is still in a volatile cache (lying firmware) can lose acknowledged commits. No software protocol can detect or repair this. Use enterprise drives with power-loss protection or a battery-backed controller cache. |
| The volatile write cache is either flushed on request or disabled. | With the cache enabled, the barrier issues a cache flush (Linux block-layer FLUSH/FUA, macOS `F_FULLFSYNC`, Windows `FlushFileBuffers`). With the cache disabled, writes are durable on completion. | Mount options or drivers that drop flushes (Linux `nobarrier` on older kernels, `libeatmydata`, virtual disks with `cache=unsafe`, Windows "Turn off Windows write-cache buffer flushing on the device") make every barrier a no-op. On macOS, plain `fsync` does not flush the drive cache, which is why ReactiveDB uses `F_FULLFSYNC`. |
| Sector writes are atomic, or torn sectors are detected. | ReactiveDB never overwrites published data in place: commits and checkpoints are new files published by rename, except that an allocated format 3 checkpoint writes only free pages and the inactive superblock slot. Every checkpoint page, superblock and journal segment carries checksums that recovery verifies. A torn write can therefore affect only an unacknowledged staged file, which recovery discards. | A device that tears a sector inside an already-flushed file (silent corruption at rest) is outside the contract. Recovery reports the checksum failure and refuses to open the damaged file rather than accepting it; restore from a backup. The crash-state experiments write whole 512-byte sectors and do not model torn sectors. |
| The filesystem honours `fsync` on directories and orders renames after the flushed file data. | The directory barrier is what makes the published name survive. | ext4 and XFS were tested. Btrfs, ZFS, APFS and NTFS are expected to honour it but were not machine-interrupted. FUSE filesystems, overlay or union filesystems and interposers are unqualified. |
| The database is on a local filesystem. | Barriers and the exclusive lease depend on local semantics. | Network filesystems (NFS, SMB/CIFS, cloud file shares) are unsupported: flush and rename semantics, close-to-open caching and lock behaviour differ by server and client configuration, so a successful return is not a durable acknowledgement there. |

Limitations:

- Only Linux has machine-interruption evidence, and only in virtual machines. The experiments assume the virtual disk honours flush exactly as the NBD log emulates. They cannot detect drive firmware or controllers that acknowledge a flush without persisting data.
- macOS and Windows have process-kill evidence (every hosted CI lane) and unit tests of their real barrier calls, but no machine-interruption evidence. A process kill keeps the operating-system cache, so it proves crash consistency of the protocol, not power-loss durability.
- The directory that contains the database must already exist durably. ReactiveDB makes the `.wal` directory durable, but not the parent of the database path.
- Durability covers the database file and its adjacent `.wal` directory together. Preserve them together.

### Process-kill drill

[`scripts/ProcessKillCrashTest.cs`](../scripts/ProcessKillCrashTest.cs) runs on every CI lane (Linux, macOS and Windows on x64 and Arm64). A disposable child process commits rows with exact SHA-256 payloads, checkpoints in all three layouts, backs up and restores, exports Parquet and saves a table snapshot. It prints an acknowledgement only after each call returns. The parent kills the whole child process tree at a seeded point (40 rounds, seed 326 by default), then requires that:

- the database passes `DatabaseIntegrity.CheckAsync` and reopens with normal recovery;
- the recovered rows are an exact prefix of the history, at a version no older than the latest acknowledged commit or checkpoint, so an unacknowledged commit is either wholly present or wholly absent;
- every acknowledged backup and restored database exists, and every published one passes the integrity check at its named version;
- the Parquet export and table snapshot are complete and no older than their acknowledgements.

Each child wait and verification is bounded by 120 seconds. Run it locally with `dotnet run --file scripts/ProcessKillCrashTest.cs [-- <rounds> <seed>]`.

### Schema recovery and SQL field scanning

Reading a checkpoint reconstructs SQL tables from their stored column declarations. The [delimiter scanner](../src/ReactiveDB/SqlGrammar.cs) walks each declaration forward, skipping paired single and double quotes before interpreting commas and nesting. This removes a regex timeout from declaration splitting during integrity checks. The normal SQL validation, list depth limit and drill deadlines still apply.

The [scanner tests](../tests/ReactiveDB.Tests/SqlDelimiterTests.cs) cover the declaration used by the process-kill workload, nested expressions, quoted punctuation and malformed input boundaries. A Windows x64 run with seed 326 completed all 40 rounds on each framework. The .NET 10 run verified 180 acknowledged commits and 85 published copies. The .NET 11 run verified 201 acknowledged commits and 97 published copies. Counts vary with scheduling. These checks cover process termination with the operating-system cache intact.

[Microbenchmarks](../benchmarks/ReactiveDB.Benchmarks/SqlDelimiterBenchmarks.cs) measured the splitter separately from file access. Each cell reports the median of 21 local Release samples of 10,000 calls after five warmups, with tiered compilation disabled. Allocations are managed bytes per call on the calling thread.

| Framework | Input | Previous time | Scanner time | Previous bytes | Scanner bytes |
| --- | --- | ---: | ---: | ---: | ---: |
| .NET 10 | Two-column declaration | 589.3 ns | 96.2 ns | 304 | 160 |
| .NET 11 | Two-column declaration | 526.3 ns | 92.2 ns | 304 | 160 |
| .NET 10 | Five expressions | 4,404.8 ns | 979.5 ns | 632 | 536 |
| .NET 11 | Five expressions | 3,815.2 ns | 807.7 ns | 632 | 536 |
| .NET 10 | First nested field | 909.5 ns | 106.6 ns | 0 | 0 |
| .NET 11 | First nested field | 852.1 ns | 104.7 ns | 0 | 0 |

## Qualifying another environment

Run interruption experiments only on an isolated, disposable fixture with its own storage and an independent observer. Never interrupt a shared host, use a production volume, or use production data. Record the package commit, operating system, filesystem and mount options, storage device and cache policy, and whether the subject was a guest or physical machine. Stopping a guest exercises virtual storage recovery, but it cannot establish what happens when the host device loses power.

The observer must record successful returns outside the failure domain, including the version and a unique marker written by each operation. A file appearing, a rename succeeding, or a marker emitted from within a write is not an acknowledgement. Keep the observer running across interruption, and keep a copy of the recovered checkpoint and journal before allowing repair, cleanup or retry.

| Interruption boundary | Required recovery observation |
| --- | --- |
| After staged data is flushed, before the journal name is published | Previously acknowledged writes survive; the unpublished operation is not replayed. |
| After journal publication, before acknowledgement | Previously acknowledged writes survive. The in-flight operation may be absent or recovered once as a complete commit; it must never be recovered partially or duplicated. |
| After acknowledgement | Reopen includes the acknowledged write and the preceding committed history with matching versions and markers. |
| During checkpoint replacement, before and after the namespace barrier and WAL pruning | Reopen includes all acknowledged writes, whether recovery uses the old checkpoint plus WAL or the replacement checkpoint. No combination may lose an acknowledged commit or replay one twice. |

The [power-loss experiment](power-loss-experiment.md) automates these checks for Linux guests. Compare recovered versions and complete row contents, not only file presence or integrity success.