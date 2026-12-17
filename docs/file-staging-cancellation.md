# Database file cancellation

Transactions and checkpoints check cancellation before serialization, after serialization and immediately before atomic publication. A token canceled by a codec prevents invoking the staging writer. A token canceled during asynchronous output leaves the last committed snapshot and checkpoint unchanged; temporary output is removed and existing journal segments remain available for recovery.

Publication is the commit boundary. Once a staged file has been moved into its destination, publication and checkpoint journal pruning complete together without cancellation checks. This avoids reporting a canceled operation after its state became durable. Output retains asynchronous write-through writes and flushing.

Opening validates its staging writer before taking the lease and checks cancellation after restoring recovered relations. A failed open releases the lease.

The deterministic TUnit tests exercise cancellation after completed file output for first commits, journal appends and checkpoints, then reopen the database to verify recovery. They also cancel while a registered codec is serializing and verify the writer is never invoked.

Reference: [FileStream.FlushAsync](https://learn.microsoft.com/en-us/dotnet/api/system.io.filestream.flushasync) documents cooperative cancellation of stream flushing.
