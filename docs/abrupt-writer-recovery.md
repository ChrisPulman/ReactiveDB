# Abrupt writer recovery drill

Run the existing process-recovery probes from the repository root with a .NET 11 SDK and both runtimes installed:

```sh
dotnet build ReactiveDB.slnx -c Release -warnaserror
dotnet run --no-build --project tests/ReactiveDB.Tests -c Release -f net10.0 -- --treenode-filter '/*/*/ProcessRecovery*/*'
dotnet run --no-build --project tests/ReactiveDB.Tests -c Release -f net11.0 -- --treenode-filter '/*/*/ProcessRecovery*/*'
```

Run the test host, not `ReactiveDB.RecoveryProbe` directly. The test host creates a disposable database, starts the writer and uses redirected pipes to wait for its signals. It terminates only the child it started and waits for that child to exit before reopening. The graceful controls release the input barrier instead and require a successful exit.

| Probe | Expected recovery |
|---|---|
| [Single transaction](../tests/ReactiveDB.Tests/ProcessRecoveryTests.cs) | After termination, the previously committed row survives and the insert paused inside the transaction callback is absent. A subsequent write succeeds. Releasing the barrier instead preserves both rows. |
| [Repeated interruptions](../tests/ReactiveDB.Tests/ProcessRecoveryCycleTests.cs) | Each cycle waits for acknowledgement and then for a second transaction to stage its changes inside the callback. Both sides of every acknowledged pair survive across reopens, including cycles with paged checkpoints. Neither side of the staged pair survives. |
| [Graceful completion](../tests/ReactiveDB.Tests/ProcessRecoveryCompletionTests.cs) | Releasing the barriers allows the pending transaction to commit; reopening recovers all expected rows and pairs. |

The `staged` signal in these probes means **the transaction callback is still running**, not that a temporary file has been flushed. Separately, [`CompletedStagingIsNotPublication`](../tests/ReactiveDB.Tests/FileStagingCancellationTests.cs) verifies in-process cancellation after writing and flushing a temporary file, before publication, for initial creation, WAL append, and checkpoint compaction. It uses an internal staging writer seam; the child probe uses the public open API and cannot stop between the real file writer's flush and rename. Watching for a temporary file would race publication and would not establish that interruption point.

To run the separate cancellation check, replace the process test filter above with `'/*/*/FileStagingCancellationTests/CompletedStagingIsNotPublication*'`.

Killing a writer leaves the OS, filesystem, and storage device running; their caches can still preserve data. These probes are evidence for process recovery on the host that ran them, not evidence for physical power loss, stable-storage qualification, or interruption after publication but before acknowledgement. For backup and restore, use the [orderly recovery runbook](recovery-drill.md).
