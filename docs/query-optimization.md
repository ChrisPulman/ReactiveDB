# Query optimization

ReactiveDB uses indexes to reduce the rows a single-table `SELECT` reads. Optimization never changes a result. The engine still evaluates the complete `WHERE` predicate on every candidate row. Statistics only affect the estimates shown by [`EXPLAIN`](explain.md). They never affect which rows are returned or which index is chosen.

## Choosing an index

The planner splits a `WHERE` clause into its top-level `AND` conjuncts. It can narrow the scan only when every conjunct is in one of these forms:

| Form | Example | Notes |
| --- | --- | --- |
| Column equals a constant | `k = 7` | Can supply an index key. |
| Column in a constant list | `k IN (1, 2, NULL)` | Can drive a single-column index probe. `NULL` members add no candidates. |
| Column compared with a constant | `v > 10`, `v <> 3` | Kept as a residual predicate. |
| Column null test | `v IS NULL`, `v IS NOT NULL` | Kept as a residual predicate. |

The constant must convert exactly to the column type. For example, `k = 'abc'` on an integer column does not qualify. Neither does a lossy numeric value or any floating-point probe. Evaluating any of these conjunct forms cannot fail. Skipping rows that the index rules out therefore cannot hide an error that a full scan would raise.

The planner falls back to a sequential scan for any other predicate. This includes `OR`, `BETWEEN`, `CASE`, arithmetic, function calls, subqueries, quoted identifiers and comparisons involving incompatible types. The same applies when the query uses sampling.

When the conjuncts allow an index, the planner considers every applicable access path:

- A primary key, unique index or lookup index whose key columns all have an equality conjunct. Other conjuncts don't prevent its use. For example, `k = 7 AND v > 10` can use an index on `k`.
- A primary key, unique index or lookup index on one column used by an `IN` conjunct.

For each path, the planner counts the exact candidate rows in the captured table snapshot. It chooses the path with the fewest candidates. If several paths have the same count, it uses this order:

1. Primary key equality
2. Unique indexes, in declaration order
3. Lookup indexes, in declaration order
4. `IN` probes, in conjunct order

Counting candidates doesn't read any rows. For a list probe, the planner performs one dictionary lookup per distinct constant.

## Statistics

Run `ANALYZE` through `Database.ExecuteSqlAsync` or `DatabaseFile.ExecuteSqlAsync`:

```sql
ANALYZE;           -- every SQL table
ANALYZE opt_i;     -- one table
```

Table targets use the session search path and accept schema-qualified or catalog-qualified names, such as `ANALYZE reporting.opt_i` and `ANALYZE reactivedb.reporting.opt_i`.

The statement returns zero. It doesn't create a commit, change the catalog version or write to the journal. It reads one committed snapshot and collects exact values for each SQL table:

- Row count.
- Null count and distinct non-null count for each column. Distinct values are compared the same way as `GROUP BY` keys, so `1` and `1.0` count as one value and lists are compared by content.
- Distinct non-null keys and keyed rows for the primary key and each unique and lookup index.

ReactiveDB publishes the results with one statistics version for the whole statement. Versions increase monotonically within a process. If collection is canceled or fails, for example because of an unknown table, nothing is published. The previous statistics remain in effect. Publication never replaces statistics from a newer table version with statistics from an older one.

Statistics are derived, in-memory metadata attached to the table schema. They aren't persisted. Reopening a `DatabaseFile` clears them. Changing the table schema, for example with `ALTER TABLE`, also clears them. After a later write, `EXPLAIN` reports `statistics_fresh False` but continues to use the older statistics for its estimates.

Retained statistics hold one entry per column and one per index, whatever the row count. They refer to the analyzed rows only weakly, so they don't keep an old snapshot alive. While it runs, `ANALYZE` holds one set of distinct non-null values per column, so its working memory grows with the number of distinct values in the table. `SqlStatisticsTests.RetainedStatisticsAreBoundedBySchema` checks the retained size at 1, 100 and 10,000 rows. Query memory budgets, peak reserved bytes and spill accounting need a query resource manager, which belongs to R18.

`ANALYZE` isn't accepted inside a `DatabaseTransaction`. Naming a view or typed table raises `InvalidOperationException`. A missing table raises `KeyNotFoundException`. Typed tables and views are skipped by a plain `ANALYZE`.

## Estimates

With statistics, the scan estimate for an index probe is the keyed row count divided by the number of distinct keys, multiplied by the number of probes. The result is rounded up and limited to the keyed row count. A sequential scan uses the analyzed row count. Without statistics, or for an index created after the last `ANALYZE`, the estimate equals the exact candidate count.

`filter_estimated_rows` multiplies the scan estimate by the selectivity of each residual conjunct. The calculation assumes that conjuncts are independent.

| Conjunct | Selectivity |
| --- | --- |
| `col = c` | Non-null fraction divided by the distinct count |
| `col IN (...)` | Number of probes times the equality selectivity, up to the non-null fraction |
| `col IS NULL` | Null fraction |
| `col IS NOT NULL` | Non-null fraction |
| Other comparisons | Non-null fraction divided by three (a documented fallback) |

If the planner can't recognize the predicate, the estimate is `unknown`.

## Plan fields

See [EXPLAIN SELECT](explain.md) for the full list. These fields describe optimization:

| Field | Meaning |
| --- | --- |
| `scan_considered` | One row per usable access path, formatted as `label index (columns): candidates`. |
| `scan`, `scan_candidate_rows` | Chosen path and its exact candidate count. |
| `scan_index` | Chosen index, such as `opt_k (k)`, `PRIMARY KEY (id)` or `UNIQUE (code)`. |
| `scan_residual` | Conjuncts that the index probe does not guarantee, or `none`. The engine still evaluates the complete predicate. |
| `scan_estimated_rows`, `scan_estimate_source` | Estimated scan rows from `statistics` or `exact` candidates. |
| `statistics_version` | Published statistics version, or `none`. |
| `statistics_fresh` | Whether the table has changed since statistics were collected. |
| `filter_estimated_rows` | Estimated rows after the residual predicate. Reported only when statistics exist and the query has a `WHERE` clause. |
| `source_rows` | `EXPLAIN ANALYZE` only. Rows produced by each bound scan during execution. |

## Verification

[`OptimizerConformanceTests`](../tests/ReactiveDB.Tests/OptimizerConformanceTests.cs) runs the OPTIMIZER-01 through 06, 09, 10 and 12 acceptance examples from the technical specification. It also checks that the planner chooses the most selective index.

[`OptimizerEquivalenceCorpusTests`](../tests/ReactiveDB.Tests/OptimizerEquivalenceCorpusTests.cs) covers OPTIMIZER-14. A deterministic xorshift generator with fixed seeds creates an indexed table and an unindexed reference table with identical rows. The indexed table has a primary key, a unique column, and single-column and composite lookup indexes.

The corpus covers these distributions:

- Uniform
- Heavily skewed, with duplicate keys
- Mostly `NULL`
- 32-bit integer boundaries
- Empty
- Single row

For each seed, the corpus generates 60 queries. It runs them before and after `ANALYZE` on both tables. The queries combine:

- Equality, `IN` with duplicates and `NULL`, ranges and null tests
- Unsupported shapes, including `OR`, `BETWEEN` and arithmetic that can overflow
- Comparisons that fail because of incompatible types
- Paging with `ORDER BY id`, global aggregates and grouped counts

Each query must return the same result on both tables. Results are compared as an ordered sequence when `ORDER BY id` fully orders them. Other results are compared as a sorted multiset of values and their .NET types. Failures are compared by exception type. A mismatch message includes the seed, distribution, statistics phase, both SQL statements, both results and both `EXPLAIN` plans. The test also requires at least one query in each distribution to use an indexed access path.

## Known limits

- Statistics apply only to SQL tables. They don't include histograms, minimum and maximum values or sampling. Estimates never prove that a result is empty.
- Index selection uses exact candidate counts, not cost-based estimates. Ranges, partial composite keys and disjunctions use a sequential scan. Joins, derived tables and table functions use their existing algorithms.
- No debug setting disables individual rules. OPTIMIZER-02 and OPTIMIZER-14 compare indexed and unindexed tables, and query snapshots taken before and after an index is created.
- OPTIMIZER-05 compares the bounded top-N path with a full sort and verifies that `LIMIT 0` reads no source rows. ReactiveDB has no external sort, so the forced external-sort variant isn't tested.
- OPTIMIZER-10 reports measured source and output rows. ReactiveDB has no structured JSON profile format, so schema validation isn't tested.
- OPTIMIZER-07, 08, 11 and 13 depend on vectorized, parallel and spilling execution. These belong to R18 and aren't covered here.
- The equivalence corpus uses integer and text columns with the default collation. It doesn't yet vary collations or include correlated subqueries.
