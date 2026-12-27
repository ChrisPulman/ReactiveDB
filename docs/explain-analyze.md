# EXPLAIN ANALYZE

EXPLAIN ANALYZE SELECT executes the bound query when enumerated and returns its plan plus actual_rows and elapsed_ms. These measure output cardinality and elapsed wall time for the whole execution. Each bound scan also reports source_rows, the rows it produced during that execution. A closed-form reduction such as `COUNT(*)` over `range(100)` reports the rows it reduced without enumerating them. A scan stopped early, for example by `LIMIT 0`, reports only the rows it produced. Counts reset at the start of each enumeration. Cancellation and execution errors propagate. EXPLAIN SELECT remains bind-only and reports no runtime fields. See [query optimization](query-optimization.md).

A lowered pipeline also reports `vectorized_batches`, the number of non-empty record batches it processed.

A [parallel reduction](vectorized-execution.md#parallel-reduction) also reports `aggregate_workers`, the number of worker states it merged.

`EXPLAIN (ANALYZE, FORMAT JSON) SELECT ...` executes the query once and returns one [structured JSON document](query-optimization.md#structured-plans) with the plan and the measurements.
