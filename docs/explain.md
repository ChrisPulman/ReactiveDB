# EXPLAIN SELECT

`EXPLAIN SELECT` binds a query without enumerating its result. Rows contain `explain_key` and `explain_value`. Scan decisions come from index selection; projection, filter, order, limit, offset, aggregate and window decisions come from the bound pipeline.

Each `scan` decision for a native SQL table is followed by `scan_candidate_rows`, an exact count from the bound table snapshot. A sequential scan reports all rows. An indexed equality or `IN` scan counts matching owners, excluding misses and duplicate probes. This is the size of the candidate set before filtering, sampling, or early termination, not a row-visit counter or a result estimate. Other source types may not emit these fields. Planning does not enumerate candidate rows to compute the count.

Each bound SELECT pipeline also reports `vectorized`. Its value lists the operators that run on the vector batch kernels, such as `scan, filter, grouped aggregate`, or `none` when the pipeline stays on the row engine. See [vectorized execution](vectorized-execution.md#sql-lowering).

[`EXPLAIN ANALYZE`](explain-analyze.md) also executes the query and reports its actual output count and elapsed time.
