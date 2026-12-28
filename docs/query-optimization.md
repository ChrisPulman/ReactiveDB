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

The planner falls back to a sequential scan for any other predicate. This includes `OR`, `BETWEEN`, `CASE`, arithmetic, function calls, subqueries and comparisons involving incompatible types. The same applies when the query uses sampling.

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

## Structured plans

`EXPLAIN (FORMAT JSON)` returns the plan as one JSON document in one row with the column `explain_json`. `EXPLAIN (ANALYZE, FORMAT JSON)` also executes the query exactly once and adds the measurements.

```sql
EXPLAIN (FORMAT JSON) SELECT id FROM opt_i WHERE k = 7 AND v > 10;
EXPLAIN (ANALYZE, FORMAT JSON) SELECT id FROM opt_i WHERE k = 7 AND v > 10;
```

The options can be in any order. `FORMAT TEXT` is the default and gives the rows described in [EXPLAIN SELECT](explain.md). An unknown or repeated option is an error.

The [version 1 schema](schemas/explain-v1.schema.json) describes the document. A new optional property or operator name can only appear together with a new schema version.

| Member | Meaning |
| --- | --- |
| `format`, `version` | `reactivedb-explain` and the schema version. |
| `mode` | `plan` or `analyze`. |
| `units` | Units of rows, times and memory. |
| `columns` | Name and SQL type of each result column. The list is empty when the columns depend on data, for example for a dynamic `PIVOT`. |
| `nodes` | Operators in depth-first order, with the parent before its children. |
| `execution` | Output rows, elapsed milliseconds, peak reserved bytes and spilled bytes. It is `null` without `ANALYZE`. |

Each operator has these members:

| Member | Meaning |
| --- | --- |
| `id`, `parent` | Position in the list and the position of the parent. The root has the parent `null`. `EXPLAIN` and `EXPLAIN ANALYZE` give the same operator the same `id`. |
| `role` | `root`, `input`, `subquery`, `definition` for a `WITH` query, or `step` for a recursive member. |
| `operator` | `projection`, `aggregate`, `window`, `join`, `set`, `recursion`, `scan`, `source`, or `query` when the statement has no single final operator. |
| `estimated_rows` | Estimated rows of a table scan. |
| `actual_rows` | Measured rows with `ANALYZE`. |
| `properties` | The other plan fields, with numbers, booleans and lists instead of text. |

A `projection`, `aggregate` or `window` operator is one bound `SELECT`. Its filter, ordering and page are properties, not separate operators. `null` means that a value is not known. For example, the engine measures scans and join results, but not every nested `SELECT`. Operators have no separate times. A `source` without properties is a generated series, a constant row, a `WITH` reference or a second use of a table that another operator already scans. A recursive member can appear more than once, because the engine binds it again after it knows the column types.

## Verification

[`OptimizerConformanceTests`](../tests/ReactiveDB.Tests/OptimizerConformanceTests.cs) runs the OPTIMIZER-01 through 06, 09, 10 and 12 acceptance examples from the technical specification. It also checks that the planner chooses the most selective index.

[`SqlExplainJsonTests`](../tests/ReactiveDB.Tests/SqlExplainJsonTests.cs) validates representative structured plans against the published schema and checks that `ANALYZE` reads its source once.

[`OptimizerEquivalenceCorpusTests`](../tests/ReactiveDB.Tests/OptimizerEquivalenceCorpusTests.cs) covers OPTIMIZER-14. A deterministic xorshift generator with fixed seeds creates an indexed table and an unindexed reference table with identical rows. The indexed table has a primary key, a unique column, a collated index, and single-column and composite lookup indexes.

The corpus covers these distributions:

- Uniform
- Heavily skewed, with duplicate keys
- Mostly `NULL`
- 32-bit integer boundaries
- Empty
- Single row

For each seed, the corpus generates 60 queries. It runs them before and after `ANALYZE` on both tables. The queries combine:

- Equality, `IN` with duplicates and `NULL`, ranges and null tests
- Text comparison with the `nocase` collation, with and without a collated index
- Correlated scalar, `EXISTS` and `NOT IN` subqueries
- Unsupported shapes, including `OR`, `BETWEEN` and arithmetic that can overflow
- Comparisons that fail because of incompatible types
- Paging with `ORDER BY id`, global aggregates and grouped counts

Each query must return the same result on both tables. Results are compared as an ordered sequence when `ORDER BY id` fully orders them. Other results are compared as a sorted multiset of values and their .NET types. Failures are compared by exception type. The test also requires at least one query in each distribution to use an indexed access path.

A mismatch message contains the seed, the distribution and statistics phase or the optimization name, both SQL statements, both results and both [structured plans](#structured-plans). `MismatchMessageReproducesTheFailure` tests this message.

### Optimizations in the corpus

Each optimization in this table also has its own seeded comparison. For the same three seeds, the optimized query runs with the vector kernels. Queries that write no temporary files also run with the scalar reference kernels. The reference uses unindexed tables, the row engine, one worker and no memory limit, or an equivalent query that the optimization does not accept. The test then checks the evidence in the last column, so an optimization that stops being selected fails the test. `DocumentedOptimizationsMatchTheCorpus` compares this list with the test cases.

| Optimization | What it does | Evidence |
| --- | --- | --- |
| primary index | Reads one row by its primary key | Scan label |
| unique index | Reads one row by a unique key | Scan label |
| lookup index | Reads the rows of one key | Scan label |
| composite index | Reads the rows of a key with several columns | Index name |
| list probe | Reads the rows of an `IN` list | Scan label |
| partial index | Uses an index with a `WHERE` clause that the query implies | Index name |
| expression index | Uses an index on an expression | Index name |
| collated index | Uses an index with a collation | Scan label |
| spatial index | Reads geometries whose bounds can match | Scan label |
| statistics estimates | Uses `ANALYZE` results for estimates | Estimate source |
| point projection | Reads a primary key without general planning | Binder result, because `EXPLAIN` always shows the general plan |
| vector filter | Filters column batches | `vectorized` |
| vector computed projection | Computes numeric columns in batches | `vectorized` |
| vector top n | Keeps the first ordered rows of a page | `vectorized` |
| vector sort | Sorts typed columns | `vectorized` |
| vector distinct | Removes duplicates in typed sets | `vectorized` |
| vector aggregate | Reduces a whole table in batches | `vectorized` |
| vector grouped aggregate | Reduces typed groups in batches | `vectorized` |
| vector aggregate filter | Applies `FILTER` to batches | `vectorized` |
| vector computed input | Computes keys and aggregate inputs in batches | `vectorized` |
| parallel aggregate | Reduces parts of a table on several workers | `vectorized` |
| integer batch join | Joins integer keys in batches | `join` |
| partitioned integer join | Joins integer keys in partitions on several workers and on disk | `join`, spilled bytes |
| packed key join | Keeps the build rows of an equality join in packed blocks | `join`, spilled bytes |
| packed predicate join | Keeps the right rows of another join in packed blocks | `join` |
| integer batch set | Combines integer sets in batches | `set_execution` |
| integer row set | Combines integer sets under a row limit | `set_execution` |
| budgeted set | Combines sets in partitions on disk | `set_execution`, spilled bytes |
| streaming concatenation | Reads `UNION ALL` inputs one after the other | `set_execution` |
| correlated index | Builds an index for an equality with an outer row | Fewer scanned rows |
| series range | Limits a generated series to a `BETWEEN` range | Fewer scanned rows |
| series reduction | Calculates aggregates of a series without its rows | Fewer scanned rows |
| bounded top n | Keeps only the rows of an ordered page | `limit` |
| grouped top n | Keeps only the groups of an ordered page | `limit` |
| empty page | Reads no rows for `LIMIT 0` | Fewer scanned rows |
| external sort | Sorts runs on disk | `sort`, spilled bytes |
| grouping spill | Groups partitions on disk | Spilled bytes |
| distinct spill | Removes duplicates in partitions on disk | Spilled bytes |
| integer window spill | Evaluates integer frames from disk | `window_execution`, spilled bytes |
| window partition spill | Evaluates window partitions from disk | `window_execution`, spilled bytes |
| recursion spill | Keeps recursive rows on disk | `recursion_execution`, spilled bytes |
| partition skipping | Skips files whose partition values cannot match | Opened files |
| Parquet row group pruning | Skips row groups whose statistics cannot match | Skipped groups |
| live filter pushdown | Sends integer filters to a live source | Received filters |

An approximate vector index is not in this list. It can return other rows than an exact search, so it is not an equivalent plan. Its recall has separate tests.

## Known limits

- Statistics apply only to SQL tables. They don't include histograms, minimum and maximum values or sampling. Estimates never prove that a result is empty.
- Index selection uses exact candidate counts, not cost-based estimates. Ranges, partial composite keys and disjunctions use a sequential scan. Joins, derived tables and table functions use their existing algorithms.
- No public setting disables individual rules. The tests select the row engine through an internal switch and compare indexed with unindexed tables.
- `EXPLAIN` does not show the closed-form series reduction, the top-N heap of the row engine or the index for a correlated equality as separate operators. The corpus uses scanned rows or the page limit as evidence for them.
- The equivalence corpus uses fixed seeds and integer, floating-point, text and point columns. It is not a proof for every query.
