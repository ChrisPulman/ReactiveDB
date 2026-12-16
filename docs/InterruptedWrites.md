# Interrupted persistent writes

The recovery regression tests truncate a published journal segment at zero bytes, within the checksum, at the checksum boundary and within its JSON payload. Recovery must reject the damaged file and retain it for inspection. Restoring the original segment must restore all committed rows and the exact database version.

A separate test leaves an incomplete checkpoint staging file beside the database. Recovery must replay the published checkpoint and journal, retain every committed row and permit checkpointing. The abandoned temporary file remains available for inspection.

The staging tests use a per-database writer to simulate access denial before file creation and disk exhaustion after writing one byte. Failed inserts and failed checkpoints must leave the published version unchanged, clean up temporary files and preserve all acknowledged rows through reopening. A subsequent insert and checkpoint must succeed. The tests do not exhaust a physical volume or simulate a power loss.

Publication is also obstructed by a test-owned directory at the expected journal segment path. The failed write must leave the committed version and rows intact. Removing that directory allows a subsequent write to succeed.

CheckpointBoundaryTests reconstructs restart immediately before replacement, after replacement with every covered segment retained, and after partial pruning. Every state also contains a later commit. Recovery must preserve each row exactly once and its version, allow compaction to prune obsolete segments, and accept a new write that survives reopening.
