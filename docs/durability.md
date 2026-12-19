# Persistence durability contract

This page defines when a file-backed `DatabaseFile` write is durably acknowledged, the stable-storage protocol behind that acknowledgement, and the platform guarantees and limits. The machine-interruption evidence is in [power-loss-experiment.md](power-loss-experiment.md). The earlier probes are in [linux-publication-barriers.md](linux-publication-barriers.md) and [windows-publication-barriers.md](windows-publication-barriers.md).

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

### Indeterminate outcomes

A barrier failure **after** the rename leaves the outcome indeterminate: the new name may or may not survive power loss. ReactiveDB then:

- throws an `IOException` that names the operation and version and wraps the platform error, and does not report success;
- does not retry the barrier, because a retried `fsync` after a failure can report success without the data being written;
- leaves the in-memory snapshot unchanged and fails every later write or checkpoint on that handle until the database is disposed and reopened, at which point recovery decides from what is on disk;
- never prunes journal segments unless the replacing checkpoint's directory barrier succeeded. If pruning's own barrier fails, the checkpoint is durable, deleted segments may reappear after a crash, and recovery ignores segments already covered by the checkpoint.

A barrier failure **before** the rename deletes the staged file and throws; nothing was published.

## Platform guarantees and limitations

| Platform | File barrier | Directory barrier | Evidence |
| --- | --- | --- | --- |
| Linux | `fsync(2)` on a descriptor opened `O_RDONLY \| O_CLOEXEC` | `fsync(2)` on the directory. Every failure is fatal. | QEMU/KVM power-cut and crash-state experiments on ext4 and XFS ([power-loss-experiment.md](power-loss-experiment.md)). |
| macOS | `fcntl(F_FULLFSYNC)`, which also asks the drive to flush its cache | `fcntl(F_FULLFSYNC)` on the directory. Every failure is fatal. | Unit tests and CI only; no machine interruption. |
| Windows | `FlushFileBuffers` on a handle opened with `GENERIC_WRITE` and `FILE_FLAG_BACKUP_SEMANTICS` | Best effort: `FlushFileBuffers` on the directory. `ERROR_INVALID_FUNCTION`, `ERROR_ACCESS_DENIED` and `ERROR_NOT_SUPPORTED` from a directory are ignored, because Windows filesystems may refuse directory handles. | Unit tests, CI and the [Windows probe](windows-publication-barriers.md); no machine interruption. NTFS journals metadata, but Windows documents no directory durability guarantee for same-volume renames. |

The calls are blittable `LibraryImport` P/Invokes and are Native AOT-compatible. Each OS uses only its own bindings.

Limitations:

- Only Linux has machine-interruption evidence, and only in virtual machines. The experiments assume the virtual disk honours flush exactly as the NBD log emulates. They cannot detect drive firmware or controllers that acknowledge a flush without persisting data. On such hardware no software protocol is durable.
- On Linux, the guarantee depends on the filesystem honouring `fsync` on files and directories. That is true of ext4 and XFS, which were tested. Network filesystems, FUSE filesystems, mounts with `nobarrier`, and `eatmydata`-style interposers are unqualified.
- The directory that contains the database must already exist durably. ReactiveDB makes the `.wal` directory durable, but not the parent of the database path.
- `DatabaseBackup`, `DatabaseRestore`, Parquet export and table storage still stage with `WriteThrough` and rename without namespace barriers. Their outputs are not durably acknowledged, so keep independent backups and verify restores.
- Durability covers the database file and its adjacent `.wal` directory together. Preserve them together.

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