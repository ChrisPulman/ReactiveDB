# Incremental typed ingestion

Use table.IngestAsync(source, chunkRows, isolate, cancellationToken) to commit bounded chunks. Each chunk uses atomic InsertAsync; earlier chunks survive later duplicate keys, source failures, and cancellation. Progress contains the committed chunk number, chunk row count, and cumulative count. Empty sources yield no progress.

The required isolate delegate must produce an independent immutable row before the source advances. Immutable source records may use an identity delegate. Mutable source rows require copying their mutable contents. The table retains these returned values.

Enumeration drives commits. Disposing after progress prevents subsequent chunks from committing and disposes the source. Cancellation discards pending uncommitted rows. Use a single InsertAsync call when the entire input must be atomic.
