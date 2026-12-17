# SQL checkpoints

`DatabaseFile.ExecuteSqlAsync` accepts `CHECKPOINT` and `FORCE CHECKPOINT`, optionally followed by a semicolon. Both call `CheckpointAsync`, consolidating the current committed snapshot and pruning covered journal segments. They return zero affected rows and do not advance the database version. Cancellation and disposal follow the same rules as the direct API.

Both forms have the same concurrency behavior: commits concurrent with a checkpoint remain available in the journal for recovery. Named databases and multi-statement SQL are not supported by this entry point.
