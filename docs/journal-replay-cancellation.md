# Journal replay cancellation

Recovery checks cancellation while discovering journal segments, between row decoders, and after the final primary-key callback. A cancelled replay discards its local index builder and releases the file lease, allowing a fresh open to recover the same durable commit.

Delta encoding checks cancellation before starting and between upsert and deletion serialization. Checkpoints still publish atomically: cancellation is honored before replacement, and pruning after a successful replacement completes without cancellation so the new checkpoint remains recoverable.

The cancellation boundaries follow the cooperative cancellation contract documented in [Cancellation in managed threads](https://learn.microsoft.com/en-us/dotnet/standard/threading/cancellation-in-managed-threads). Synchronous user codecs cannot be interrupted internally; cancellation is observed when each codec returns.
