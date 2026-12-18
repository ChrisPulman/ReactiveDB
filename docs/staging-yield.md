# Bounded synchronous file staging

File writes and checkpoints estimate serialization work before invoking row codecs. A table header and each stored row count as work; journal appends count touched keys instead of the full table. Counts aggregate across tables. At 256 work units, staging resumes on the thread pool without capturing the caller's synchronization context. Smaller operations retain their synchronous serialization path.

This is a scheduling estimate, not a byte or execution-time limit: one unusually large row or an expensive application codec can still take substantial time. Codecs execute once. Checkpoint snapshots remain immutable and journal change sets belong to their completed transaction.

Serialization remains outside the publication lock. Cancellation and disposal are checked after the scheduling boundary; publication still checks disposal, cancellation and transaction conflicts under the lock. Unpublished temporary files are removed on failure. Disposal releases ownership immediately and prevents an in-flight operation from publishing.

`StagingYieldTests` uses a codec rendezvous to prove the calling thread regains control while large checkpoint and journal serialization is suspended. The caller then cancels or disposes before releasing the codec; recovery verifies that no proposed state was published. `StagingYieldBenchmarks` measures checkpoint and journal staging for 1, 256 and 100,000 rows.

The scheduling boundary uses [.NET ForceYielding](https://learn.microsoft.com/dotnet/api/system.threading.tasks.configureawaitoptions), without the option to capture the caller's context.
