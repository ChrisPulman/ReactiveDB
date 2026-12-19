# Power-loss experiment (R07)

Machine-interruption evidence for [R07 (#326)](https://github.com/ChrisPulman/ReactiveDB/issues/326). It tests the acknowledgement contract in [durability.md](durability.md) by cutting power to a Linux virtual machine while ReactiveDB commits, and by checking every crash state that the recorded block I/O allows.

## Method

The harness, [`tests/ReactiveDB.PowerLoss`](../tests/ReactiveDB.PowerLoss), and the guest workload, [`tests/ReactiveDB.PowerLoss.Guest`](../tests/ReactiveDB.PowerLoss.Guest), are pure C#. The guest is published as a Native AOT linux-x64 binary.

1. **Recording.** The host formats a fresh raw ext4 (128 MiB) or XFS (320 MiB) image. A pure C# NBD server serves it to QEMU as the guest's test disk (`cache=none`, so the guest sees a volatile write cache and sends flushes). The server handles requests one at a time in arrival order and logs every WRITE (with data), FLUSH, FUA flag and TRIM.
2. **Workload.** A Fedora Cloud guest, booted with KVM and a cloud-init NoCloud seed ISO, mounts the test disk with default options. It runs `guest run`: it creates table `items`, then commits 24 rows, each with an exact SHA-256 payload, through `ExecuteSqlAsync`/`WriteAsync`. Every sixth commit it checkpoints, cycling through the legacy, paged and format 3 layouts, then writes a `DatabaseBackup` of the checkpointed version and restores that backup to a new database with `DatabaseRestore`.
3. **Acknowledgements outside the failure domain.** After each call returns, the guest writes `ACK <version> <row>`, `CKPT <version> <layout>`, `BACKUP <version>` or `RESTORE <version>` to a virtio-serial port. The host receives that port over a socket and records each line at the current position in the block log. The block log and the acknowledgements therefore share one host timeline.
4. **Power cut.** The host sends SIGKILL to QEMU after `DONE`, or, in random runs, as soon as the seeded acknowledgement count (21, seed 4242) arrives, while the guest is still committing.
5. **Crash states** (CrashMonkey/ALICE style, seed 326 or 4242). The log is split into windows at each FLUSH. For each window, a crash state contains every request before the window's opening flush (completed FUA writes would also count, but none were issued). Then it adds one subset of the window's unflushed writes: none, all, or three seeded random subsets. The crash point is the end of the window. Every acknowledgement recorded before the next flush must survive.
6. **Checking.** A second guest boots once. For each state, the host exports a copy-on-write overlay over NBD and hot-plugs it through QMP as a SCSI disk. The guest mounts the overlay (journal replay goes into a private overlay), runs `guest check` and unmounts. It then runs `e2fsck -fn` or `xfs_repair -n`. `guest check` runs `DatabaseIntegrity.CheckAsync`, opens the database with normal recovery, and requires rows `1..n` to have exactly the expected payloads at version `n + 1`.

A state passes only when all of the following hold:

- the mount succeeds and fsck is clean;
- the recovered state is an exact prefix of the commit history;
- the integrity check passes;
- the recovered version is at least the highest acknowledged version, or the database is absent and nothing was acknowledged;
- every backup and restored database present passes the integrity check at its named version, and every acknowledged one is present.

Any other result fails, including a silently accepted corruption or a missing acknowledged commit.

## Results

The historical baseline was `ead7187007f8620f2df1f06ff59c5607ab34ada1` (stage with `WriteThrough`, flush and rename without a directory barrier). [PR #593](https://github.com/ChrisPulman/ReactiveDB/pull/593) recorded the fix at head `96c11f214a3b7504ff8eae1fb010c51855a9cb2b` and merged as `39ad80cd3b8f902514b570a53f582ee1535e34da`. These identifiers establish source history. The archived run labels alone cannot establish the exact guest binary used for each trial.

| Build | Filesystem | Power cut | Requests (writes/flushes) | Acks | Checkpoints (each with a backup and a restore) | Crash states | Failed |
| --- | --- | --- | --- | --- | --- | --- | --- |
| main | ext4 | after `DONE` | 210 (128/82) | 25 | 4 | 282 | **192** |
| main | ext4 | after ack 21 | 176 (108/68) | 21 | 3 | 235 | **158** |
| main | XFS | after `DONE` | 160 (80/80) | 25 | 4 | 160 | **96** |
| main | XFS | after ack 21 | 132 (66/66) | 21 | 3 | 132 | **78** |
| fix | ext4 | after `DONE` | 423 (218/205) | 25 | 4 | 462 | 0 |
| fix | ext4 | after ack 21 | 346 (179/167) | 21 | 3 | 377 | 0 |
| fix | XFS | after `DONE` | 328 (125/203) | 25 | 4 | 250 | 0 |
| fix | XFS | after ack 21 | 267 (102/165) | 21 | 3 | 204 | 0 |

The acknowledgement count includes `ACK 1 0` for the table-creating commit. No run issued FUA or TRIM requests; the guest kernel turned FUA into flushes on the virtio disk.

On `main`, 524 of 809 crash states failed. Each failure mounted cleanly, passed fsck and passed the integrity check, and every database, backup and restored copy present recovered a valid prefix. 407 states silently lacked the most recently acknowledged commit: the rename had been acknowledged, but no directory barrier made it durable before the filesystem's next journal commit. In 18 of them the database did not exist at all after its creation had been acknowledged. The other 117 recovered every acknowledged commit but lacked an acknowledged backup or restored database, for the same reason. Recovery never accepted a corrupted state.

With the fix, all 1,293 crash states recovered every acknowledged commit with exact contents, and every acknowledged backup and restored database at its named version. The recording connection's abrupt close at the power cut is expected; no NBD protocol failure occurred. The per-run `summary.txt`, `results.tsv`, `requests.tsv` and `acknowledgements.tsv` files are in [`evidence/r07-power-loss`](evidence/r07-power-loss).

## Environment

| Component | Version |
| --- | --- |
| Host | Windows 11 build 26300, WSL2 distribution Fedora Linux 45, kernel `6.18.58.1-microsoft-standard-WSL2`, 16 vCPU, 15 GiB RAM, nested KVM |
| QEMU | `qemu-system-x86-core-11.1.3-1.fc45`, `qemu-img-11.1.3-1.fc45`, machine `q35`, `accel=kvm`, 2 vCPU and 1 GiB per guest |
| Guest image | `Fedora-Cloud-Base-Generic-45-1.4.x86_64.qcow2`, SHA-256 `50bdc5e70f6a24f540932d15411c1c6ae9fcfa40fb990d876d83c5cc823b2ad0`, verified against the release `CHECKSUM` |
| Guest | kernel `7.2.11-300.fc45.x86_64`, `e2fsprogs-1.47.4-2.fc45`, `xfsprogs-7.1.1-1.fc45`, host-formatted filesystems with default mount options (ext4 `data=ordered`) |
| .NET | SDK `11.0.100-rc.3.26522.148`, guest published Native AOT for `net11.0` `linux-x64` |

## Reproduce

Use a disposable Linux host or WSL2 distribution with `/dev/kvm`, QEMU, `qemu-img`, `genisoimage`, `mkfs.ext4`, `mkfs.xfs` and the .NET 11 SDK. Build the guest on a distribution whose glibc is no newer than the guest image's. All files stay under the work directory. The harness formats only image files in that directory, and never touches host disks or power.

```bash
mkdir -p ~/r07/images && cd ~/r07/images
u=https://dl.fedoraproject.org/pub/fedora/linux/releases/45/Cloud/x86_64/images
curl -LO $u/Fedora-Cloud-45-1.4-x86_64-CHECKSUM -LO $u/Fedora-Cloud-Base-Generic-45-1.4.x86_64.qcow2
sha256sum -c --ignore-missing Fedora-Cloud-45-1.4-x86_64-CHECKSUM

cd <repository>
dotnet publish tests/ReactiveDB.PowerLoss.Guest -c Release -f net11.0 -r linux-x64 -o ~/r07/guest
dotnet build tests/ReactiveDB.PowerLoss -c Release -f net11.0 -o ~/r07/harness

# <qemu> <base.qcow2> <guest> <work> <ext4|xfs> <commits> <every> <seed> <done|random> <subsets>
dotnet ~/r07/harness/ReactiveDB.PowerLoss.dll /usr/sbin/qemu-system-x86_64 \
  ~/r07/images/Fedora-Cloud-Base-Generic-45-1.4.x86_64.qcow2 ~/r07/guest/ReactiveDB.PowerLoss.Guest \
  ~/r07/runs/fix-ext4-done ext4 24 6 326 done 3
```

Use seed `326` with `done`, and seed `4242` with `random`, for both filesystems. For the baseline, publish the guest from the pinned historical baseline (`git worktree add ../main ead71870`, then copy `tests/ReactiveDB.PowerLoss.Guest` into that worktree). The process exits `0` only when every state passes. Each run takes 3 to 10 minutes; the eight runs can execute in parallel on this host. The publish step may report a missing XML documentation file after linking; the native binary is still produced.

## Limits

- The virtual disk honours flush exactly as the NBD log models it: data written before a completed flush is durable, and later writes may persist in any subset. Drive firmware or controllers that acknowledge flushes without persisting data cannot be detected; on such hardware no software protocol is durable.
- Crash states are bounded: for each flush window, the empty, full and three seeded random subsets of in-flight writes, not every subset. Writes are applied in whole 512-byte sectors, so torn sectors are not modelled.
- Only Linux ext4 and XFS on Fedora 45 guest kernels were tested, in a virtual machine on a WSL2/Hyper-V host. Bare-metal hardware, macOS and Windows were not machine-interruption tested.
- The workload covers commits, the three checkpoint layouts, journal pruning, backup and restore. Parquet export and table snapshots use the same barrier code path and are covered by unit tests and the hosted process-kill drill ([durability.md](durability.md#process-kill-drill)), not by power cuts.