# Linux publication barrier probe

Preliminary evidence for [R07 (#326)](https://github.com/ChrisPulman/ReactiveDB/issues/326). This standalone probe records which Linux system calls a strict local-filesystem publication sequence needs and whether a given kernel and filesystem accept them. The probe itself does not change `DatabaseFile`. `DatabaseFile` now issues the file and directory barriers by default; see [durability.md](durability.md) for the acknowledgement contract and [power-loss-experiment.md](power-loss-experiment.md) for the machine-interruption evidence.

## Run

From a Linux checkout with a .NET 10 or .NET 11 SDK and the Native AOT prerequisites (`clang` and `zlib` development files):

```sh
dotnet run scripts/LinuxPublicationBarrierProbe.cs -p:TargetFramework=net11.0 -- /path/to/existing/directory
dotnet publish scripts/LinuxPublicationBarrierProbe.cs -p:TargetFramework=net10.0 -o artifacts/barrier-net10
artifacts/barrier-net10/LinuxPublicationBarrierProbe /path/to/existing/directory
```

Each argument must be an existing absolute directory; with no arguments the probe uses the temporary directory. In each parent it creates one `reactivedb-barrier-<guid>` child, refuses to reuse an existing name, works only inside that child and removes only that child, including after failure. It needs no privileges, writes a few hundred bytes and never powers off or suspends a machine or VM.

Exit codes and outcomes:

- `0` (`PASS`): every call succeeded on every target, and each target's filesystem type is on the allowlist below. `PASS` is evidence about system calls only; it does not qualify any filesystem for a durability guarantee.
- `1` (`FAIL`): a call or verification failed. If a namespace change was already visible, the message also says `INDETERMINATE`: the change may or may not survive power loss.
- `2`: invalid arguments.
- `3` (`UNSUPPORTED`): unsupported platform or architecture, a filesystem type not on the allowlist, or a call rejected as unsupported. No result is drawn for that target. An unsupported rejection after a visible rename is also marked `INDETERMINATE`.

## Mechanism

The probe binds `open`, `fsync`, `close` and `renameat2` from the platform C library with source-generated `LibraryImport`. It needs no third-party package or native binary, and Native AOT publication produces no trimming or AOT warnings. It opens directories with `O_RDONLY | O_DIRECTORY | O_CLOEXEC` and calls `fsync` once per barrier. Staged files are synchronized with one direct `fsync` on the `FileStream` handle, not `FileStream.Flush(true)`; see [fault injection](#syscall-fault-injection). `O_DIRECTORY` differs by architecture: `0x10000` on x86 and x64, and `0x4000` on Arm and Arm64. Before trusting the value, the probe opens a regular file with it and requires `ENOTDIR`. Other architectures report `UNSUPPORTED` before any barrier is attempted.

Managed directory handles are not used: `File.OpenHandle` on a directory throws `UnauthorizedAccessException` on Windows and WSL.

## Sequence and required barriers

The sequence models runtime publication paths: checkpoint, new journal directory, journal segment, checkpoint replacement, then pruning.

| Step | Operation | Barrier | Reason |
|---|---|---|---|
| 1 | Create the database directory | `fsync(new directory)`, then `fsync(parent)` | `mkdir` adds an entry to the parent. The new entry is durable only after the parent is synchronized. |
| 2 | Stage the initial checkpoint at a unique sibling | `fsync(staged file)` | Data and inode reach stable storage before the name is published. |
| 3 | `File.Move(temporary, checkpoint)` | `fsync(database directory)` | A rename changes only the directory. Without this barrier, the old namespace may return after power loss. |
| 4 | Create `<checkpoint>.wal` for the first time | `fsync(journal)`, then `fsync(database directory)` | The runtime's `Directory.CreateDirectory` in `JournalFiles.Destination` creates this directory lazily. Segments in it are unreachable after power loss if the parent entry is lost. |
| 5 | Stage, flush and publish a segment | `fsync(journal)` | Commit acknowledgement depends on the segment name, not just its data. |
| 6 | Stage, flush and `File.Move(..., overwrite: true)` over the checkpoint | `fsync(database directory)` | A same-directory replacement is atomic in the namespace. It is durable only after the parent barrier. |
| 7 | Delete covered segments | `fsync(journal)` | Pruning is ordered strictly after step 6. |
| 8 | Stage and flush, then `renameat2(dirfd, staging, dirfd, existing, RENAME_NOREPLACE)` | none; must fail | Atomic no-replace must return `EEXIST` and leave both files byte-for-byte unchanged. |
| 9 | `renameat2(dirfd, staging, dirfd, new, RENAME_NOREPLACE)` | `fsync(dirfd)` on the same held descriptor | Atomic create-only publication followed by the same directory barrier. |

A directory that already exists and has been synchronized does not need its parent synchronized again. The parent barrier is required only when a step creates, renames or removes an entry.

## Observed contract

These system calls are from `strace` on the Native AOT binaries, with paths shortened:

```text
openat(..., "probe.dbrx.<guid>.tmp", O_WRONLY|O_CREAT|O_EXCL|O_NOCTTY|O_CLOEXEC, 0666) = 6
fsync(6) = 0                                    # staged data
lstat("probe.dbrx") = -1 ENOENT                 # File.Move(no overwrite) existence check
rename("probe.dbrx.<guid>.tmp", "probe.dbrx") = 0
openat(..., "database", O_RDONLY|O_CLOEXEC|O_DIRECTORY) = 6
fsync(6) = 0                                    # directory barrier
rename("probe.dbrx.<guid>.tmp", "probe.dbrx") = 0  # File.Move(overwrite: true), no existence check
openat(..., "database", O_RDONLY|O_CLOEXEC|O_DIRECTORY) = 6
renameat2(6, "published.dbrx.<guid>.tmp", 6, "existing.dbrx", RENAME_NOREPLACE) = -1 EEXIST
close(6) = 0
openat(..., "database", O_RDONLY|O_CLOEXEC|O_DIRECTORY) = 6
renameat2(6, "published.dbrx.<guid>.tmp", 6, "published.dbrx", RENAME_NOREPLACE) = 0
fsync(6) = 0                                    # barrier on the held descriptor
close(6) = 0
```

- `FileStream.Flush(true)` issues `fsync`, not `fdatasync`, but it filters some errors; see [fault injection](#syscall-fault-injection).
- Both `File.Move` overloads issue a single same-directory `rename(2)`. No copy or `link`/`unlink` fallback was observed, because source and destination share a directory and a filesystem.
- `File.Move` without overwrite checks with `lstat` and then calls `rename`. This is check-then-act, not `renameat2(RENAME_NOREPLACE)`. Exclusion therefore depends on the database lease, not on the system call.
- `renameat2(..., RENAME_NOREPLACE)` closes that gap atomically in the kernel. Both names are resolved relative to one held directory descriptor, and the same descriptor is then passed to `fsync`. The probe never falls back to `File.Move` or `rename`. A missing C library export (glibc before 2.28) is reported as `ENOSYS`, and `ENOSYS`, `EINVAL` and `EOPNOTSUPP` are reported as `UNSUPPORTED`. After such a failure, the probe also confirms the destination was not created.
- `EEXIST` alone does not prove support. The kernel checks an existing target before asking the filesystem about the flag, so WSL `9p` returns `EEXIST` for step 8 but `EINVAL` for step 9.
- `rename(2)` is atomic in the namespace. A failure or crash leaves the old or the new name, but that says nothing about durability until the directory barrier succeeds.

## Failure semantics

If a directory barrier fails after `rename` or `unlink` has made a change visible, the outcome is **indeterminate**. The new name may or may not survive power loss. The probe reports `INDETERMINATE` with the `errno`, does not report success and does not retry. A retried `fsync` may return success after the kernel has discarded the dirty state. A strict implementation must surface the failure to the caller as unconfirmed, not as success or as a clean rollback. It must not retry automatically. It must not prune covered WAL segments until the barrier on the new checkpoint's directory (step 6) succeeds. A checkpoint whose namespace barrier has not been confirmed cannot be used to delete the journal history that might still be needed to rebuild it.

`EINVAL`, `EOPNOTSUPP` and `EROFS` are reported as `UNSUPPORTED`. Other errors, such as `EIO` or `ENOSPC`, are reported as `FAIL`. Storage-level `fsync` failures were not produced, because doing so safely needs a faulting block device or device-mapper target and therefore privileges. Syscall-level injection is described next.

## Syscall fault injection

`strace` can replace the return value of a chosen system call in the probe process only. The storage is not faulted, and the kernel performs no work for an injected call. An injected `-1 EIO` therefore proves how the probe reacts to a reported error. It is not evidence of a real storage failure, a lost write or power loss, and it says nothing about what the device holds.

Choose occurrences from a clean trace rather than guessing. All `fsync` calls run on the main thread, which keeps the per-thread count stable. With `-y`, each descriptor shows its path:

```sh
bin=artifacts/barrier-net10/LinuxPublicationBarrierProbe   # or the net11.0 publish output
scratch=$HOME                                              # an existing ext4 directory you own
strace -f -y -e trace=fsync -o clean.txt "$bin" "$scratch"
grep 'fsync(' clean.txt | sed -n '9p;10p'
# fsync(6<.../database/probe.dbrx.<guid>.tmp>) = 0   staged replacement checkpoint, before its rename
# fsync(6<.../database>) = 0                          database directory, after the replacement rename and before the segment unlink
strace -f -y -e trace=fsync,rename,renameat2,unlink -e inject=fsync:error=EIO:when=9  -o eio9.txt  "$bin" "$scratch"; echo $?
strace -f -y -e trace=fsync,rename,renameat2,unlink -e inject=fsync:error=EIO:when=10 -o eio10.txt "$bin" "$scratch"; echo $?
strace -f -y -e trace=fsync,rename,renameat2,unlink -e inject=fsync:error=EINVAL:when=9 -o inval9.txt "$bin" "$scratch"; echo $?
```

A clean run makes 15 `fsync` calls on ext4. Confirm that occurrences 9 and 10 are the paths shown above, and that every injected trace contains exactly one `(INJECTED)` line on the expected path. On a failure the probe prints the remaining entries, with each payload's label, before it removes its directory.

| Injection | Probe output | Exit | Namespace before cleanup | Trace after the injected call |
|---|---|---|---|---|
| `EIO` at #9 (staged replacement data) | `FAIL: fsync failed with errno 5 ... on staged data before rename. Nothing was published. No retry was attempted.` | 1 | `probe.dbrx` = `checkpoint-1`; segment `segment-1` present | Only `unlink` of the staging file and then the cleanup; no `rename`, no second `fsync` |
| `EIO` at #10 (directory after replacement) | `FAIL: fsync failed with errno 5 ... during checkpoint replacement rename. Outcome INDETERMINATE ...` | 1 | `probe.dbrx` = `checkpoint-2`; covered segment `segment-1` still present | No further `fsync`; the segment's only `unlink` is in the recursive cleanup, after the inventory |
| `EINVAL` at #9 | `UNSUPPORTED: fsync failed with errno 22 ... Nothing was published.` | 3 | `checkpoint-1`; segment present | As for `EIO` at #9 |

These results were identical for the Native AOT .NET 10.0.14 and .NET 11.0.0-rc.3 binaries.

An earlier revision staged data with `FileStream.Flush(true)`. The same injections exposed that `Flush(true)` does not always report `fsync` failures:

| Injected at #9 | .NET 10.0.14 | .NET 11.0.0-rc.3 |
|---|---|---|
| `EIO` | Ignored; the rename went ahead and the run reported `PASS`, exit 0 | `IOException`; no rename, exit 1 |
| `EINVAL` | Ignored; `PASS`, exit 0 | Ignored; `PASS`, exit 0 |

`Flush(true)` therefore cannot serve as a fail-closed staging barrier on these builds, so the probe now calls `fsync` directly and fails closed on any error. The runtime stages with `FileOptions.WriteThrough` and does not call `Flush(true)`. Its error path under the same injection has not been measured; doing so is outside this standalone probe.

## Filesystem allowlist

No filesystem is qualified for a durability guarantee. `ext4`, `xfs` and `btrfs` form an allowlist of local block-backed filesystem types that are eligible for a `PASS` result. Of these, only `ext4` on WSL2 has been observed; `xfs` and `btrfs` have not been exercised. On every other type, including `tmpfs`, `ramfs`, `9p` (WSL `drvfs`), FUSE, NFS, SMB and `virtiofs`, the probe still runs every call but reports `UNSUPPORTED`. `tmpfs` returns success from `fsync` without any persistence. Network and virtualized filesystems delegate the barrier to another host whose guarantees the probe cannot observe.

## Recorded evidence

| Environment | Build | Target | Result |
|---|---|---|---|
| WSL2 Fedora 45, kernel 6.18.58.1-microsoft-standard-WSL2, glibc 2.44, linux-x64 | Native AOT .NET 11.0.0-rc.3.26522.148 and .NET 10.0.14 | `/home` on `ext4` (`data=ordered,discard`) | `PASS` for all calls, including `EEXIST` refusal and no-replace publication; exit 0 |
| Same | Same | `/tmp` on `tmpfs` | All calls succeeded; `UNSUPPORTED`, exit 3 |
| Same | Same | `/mnt/c` on `9p` (`drvfs`) | Steps 1 to 8 succeeded. Step 9 `renameat2` returned `EINVAL`, with no fallback and no destination created. `UNSUPPORTED`, exit 3 |
| Windows 11 x64 | JIT .NET 11.0.0 | n/a | `UNSUPPORTED: platform is not Linux`, exit 3 |

Not verified: Arm64 Linux, `xfs`, `btrfs`, bare-metal Linux, macOS, and a C library without `renameat2`. The Arm64 `O_DIRECTORY` value comes from Linux UAPI headers and is checked by the self-test at run time, not on hardware here.

## Limitations

A successful system call shows only that the kernel accepted the request. It is not evidence of physical durability. The WSL2 `ext4` volume is a virtual disk on a Windows host. Its flush reaches the hypervisor and host storage stack, and drive write caches and controller behavior remain outside the probe's view. Process exit, `PASS` and successful ReactiveDB API calls are not power-loss evidence. The machine-interruption evidence is recorded separately in [power-loss-experiment.md](power-loss-experiment.md).
