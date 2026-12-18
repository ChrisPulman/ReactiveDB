# Checkpoint journal cleanup

Checkpoint discovery uses the same cancellable, ordered journal discovery as recovery. Discovery and staging finish before the replacement checkpoint is published. Invalid segment names therefore leave both the old checkpoint and all committed journal files intact; previously malformed names could fail cleanup after checkpoint replacement. Repair malformed journal names before retrying.

After a successful replacement, cleanup deletes only captured versions covered by that checkpoint. Each ownership interval removes at most 64 paths, then releases the lock and yields before continuing. Concurrent commits beyond the captured checkpoint version remain available for replay. Newer concurrent checkpoints cannot be replaced by older ones.

Cancellation is observed before publication. Once published, cleanup does not observe cancellation, so callers never receive a cancellation error for a checkpoint that already succeeded. Disposal is checked under the ownership lock before every batch. If ownership has been released, cleanup ends successfully and leaves any remaining covered files for recovery to ignore. Those files can be removed by the next checkpoint.
