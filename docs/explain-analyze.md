# EXPLAIN ANALYZE

EXPLAIN ANALYZE SELECT executes the bound query when enumerated and returns its plan plus actual_rows and elapsed_ms. These measure output cardinality and elapsed wall time for the whole execution. Cancellation and execution errors propagate. EXPLAIN SELECT remains bind-only. A lowered pipeline also reports `vectorized_batches`, the number of non-empty record batches it processed.
