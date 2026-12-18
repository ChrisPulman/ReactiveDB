# Persistence durability boundary

ReactiveDB does not currently promise that a successful file-backed commit survives machine or power loss. A commit is serialized to a unique sibling file, written through an asynchronous `FileStream`, flushed with `FlushAsync`, and published by moving the completed file into the checkpoint or journal namespace before the in-memory snapshot is advanced.

`FlushAsync` drains managed stream buffers to the operating system. `FileOptions.WriteThrough` requests write-through behavior from the operating system, but neither operation alone demonstrates that file contents and the changed directory entry have reached stable media on every supported filesystem, device, and platform. ReactiveDB does not currently issue and verify a platform-specific stable-storage barrier for both data and namespace publication. A successful commit therefore confirms application-level publication, not power-loss durability.

Keep independent backups and preserve the checkpoint with its adjacent `.wal` directory. Do not infer machine-failure guarantees from process termination, clean reopen, recovery tests, successful Windows/Linux/macOS CI, or Native AOT smoke tests. The supported platform matrix records tested configurations only. R07 ([#326](https://github.com/ChrisPulman/ReactiveDB/issues/326)) remains open until the acknowledgement contract, stable-storage protocol, and platform-specific filesystem and machine-interruption evidence are established.

Checkpoint replacement writes and flushes a staged sibling, moves it over the checkpoint, and then prunes journal segments covered by that snapshot. This ordering is exercised by process-recovery tests; it is not evidence that the rename and WAL deletion are durable across sudden power loss.

## Qualifying a strict durability implementation

Run interruption experiments only on an isolated, disposable fixture with its own local storage and an independent observer. Never interrupt a shared host, use a production volume, or use production data. Record the package commit, operating system, filesystem and mount options, storage device and cache policy, and whether the subject was a guest or physical machine. Stopping a guest can exercise virtual storage recovery, but cannot establish what happens when the host device loses power.

The observer must record successful `WriteAsync` returns outside the failure domain, including the version and a unique marker written by each operation. Stage markers must be distinct from acknowledgements: a file appearing, a rename succeeding, or a marker emitted from within a write is not evidence that the caller saw success. Keep the observer running across interruption and retain a copy of the recovered checkpoint and journal before allowing any repair, cleanup, or retry.

| Interruption boundary | Required recovery observation |
| --- | --- |
| After staged data is flushed, before the journal name is published | Previously acknowledged writes survive; the unpublished operation is not replayed. |
| After journal publication, before acknowledgement | Previously acknowledged writes survive. The in-flight operation may be absent or recovered once as a complete commit; never recover a partial commit or duplicate its marker. |
| After acknowledgement | Reopen includes the acknowledged write and the preceding committed history with matching versions and markers. |
| During checkpoint replacement, before and after the namespace barrier and WAL pruning | Reopen includes all acknowledged writes, whether recovery uses the old checkpoint plus WAL or the replacement checkpoint. No combination may lose an acknowledged commit or replay one twice. |

Use the same deterministic workload with a clean shutdown as a control, then repeat each boundary on fresh fixtures. Compare recovered versions and complete row contents, not only file presence or integrity success. Report per-boundary trial counts, failures, and environments, and keep successful OS barrier probes separate from interruption results. Uninstrumented boundaries and untested filesystems stay unqualified; this procedure does not turn the current implementation into strict mode.
