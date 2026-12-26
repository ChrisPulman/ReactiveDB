# SQL checkpoints

Use `CALL checkpoint()` or `CALL force_checkpoint()` with `ExecuteSqlAsync` or in a connection script. Both return zero affected rows and produce no result set. The optional single VARCHAR literal selects a catalog, for example `CALL checkpoint('reactivedb')` or `CALL force_checkpoint('archive')`. `reactivedb` names the primary catalog and `main` names its schema. Without an argument, a connection uses its selected catalog and a direct handle uses its primary catalog. Unknown names and read-only targets fail before storage maintenance. In-memory databases complete successfully without writing files.

Both calls capture committed state, serialize it outside publication locks and prune only the journal segments covered by the published checkpoint. Readers can continue using older pinned snapshots. Concurrent commits after the checkpoint boundary remain in the journal for recovery. `force_checkpoint` uses the same safe boundary and never aborts user transactions.

A connection with an explicit transaction rejects either call without committing, rolling back or failing that transaction. Roll back or commit explicitly before maintenance. Atomic database batches likewise do not run maintenance inside their transaction. Cancellation is observed before publication. Once published, pruning finishes without reporting cancellation. Existing `CHECKPOINT` and `FORCE CHECKPOINT` commands remain available. Use the function forms as standalone `CALL` commands. `SELECT` expressions and table sources cannot invoke them.

`SqlCheckpointCallTests` covers persistence and journal replay after checkpoint reopen, pinned readers, attachment routing, read-only errors, unknown catalogs, transaction rejection, memory handles, scripts and argument parsing.
