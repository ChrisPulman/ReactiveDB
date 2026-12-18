Journal recovery yields before discovering published segments and after every 256 segment names. Discovery still validates every published name and sorts the complete set by commit number before replay, retaining gap detection and transaction order.

Legacy SHA256 verification uses the direct runtime hash for payloads up to 64 KiB, checking cancellation before and after it. Larger payloads consume at most 64 KiB between scheduling points and check cancellation around each batch; the final batch does not yield. The stored digest and file format are unchanged. JSON DOM parsing remains a synchronous runtime operation; cancellation is checked immediately before and after it, and a cancelled parse result is disposed before returning. Recovery never publishes a partial catalog or modifies durable files.

JournalRecoveryWorkTests covers multi-batch discovery, legacy digest equivalence, malformed names, pre-cancellation and cancellation while a hash batch is consumed. JournalRecoveryYieldBenchmarks measures reopening 1 or 257 small durable deltas and materializes the recovered row count.

Runtime contracts: https://learn.microsoft.com/dotnet/api/system.threading.tasks.configureawaitoptions and https://learn.microsoft.com/dotnet/api/system.security.cryptography.incrementalhash.gethashandreset .
