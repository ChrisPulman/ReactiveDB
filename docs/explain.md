# EXPLAIN SELECT

`EXPLAIN SELECT` binds a query without enumerating its result. Rows contain `explain_key` and `explain_value`. Scan decisions come from index selection; projection, filter, order, limit, offset, aggregate and window decisions come from the bound pipeline.

Each `scan` decision for a native SQL table is followed by `scan_candidate_rows`, an exact count from the bound table snapshot. A sequential scan reports all rows. An indexed equality or `IN` scan counts matching owners, excluding misses and duplicate probes. This is the size of the candidate set before filtering, sampling, or early termination, not a row-visit counter or a result estimate. Other source types may not emit these fields. Planning does not enumerate candidate rows to compute the count.

For a native SQL table, the scan also reports:

| Field | Meaning |
| --- | --- |
| `scan_considered` | One row per usable indexed access path, `label index (columns): candidates`, emitted before `scan`. |
| `scan_index` | Chosen index, such as `opt_k (k)`, `PRIMARY KEY (id)` or `UNIQUE (code)`. Indexed scans only. |
| `scan_residual` | Conjuncts the index probe does not guarantee, or `none`. Indexed scans only. The complete predicate is still evaluated on every candidate. |
| `scan_estimated_rows` | Estimated scan rows. |
| `scan_estimate_source` | `statistics` when the estimate comes from `ANALYZE`, otherwise `exact` (the candidate count). |
| `statistics_version` | Published statistics version for the table, or `none`. |
| `statistics_fresh` | `True` when the table has not changed since `ANALYZE`. Present only with statistics. |
| `filter_estimated_rows` | Estimated rows after the residual predicate, or `unknown` for unrecognized predicates. Present only with statistics and a `WHERE` clause. |

The planner chooses the access path with the fewest exact candidates. Statistics change only the estimates. See [query optimization](query-optimization.md) for recognized predicates, `ANALYZE`, estimate formulas and known limits.

`EXPLAIN (FORMAT JSON) SELECT ...` returns the same decisions as one [structured JSON document](query-optimization.md#structured-plans).

[`EXPLAIN ANALYZE`](explain-analyze.md) also executes the query and reports its actual output count and elapsed time.

Each bound SELECT pipeline also reports `vectorized`. Its value lists the operators that run on the vector batch kernels, such as `scan, filter, grouped aggregate`, or `none` when the pipeline stays on the row engine. See [vectorized execution](vectorized-execution.md#sql-lowering).
