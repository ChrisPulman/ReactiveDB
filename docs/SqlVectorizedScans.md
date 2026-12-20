# Vectorized direct-column scans

Direct table SELECTs with column projections use batches of at most 2048 records.
An exact index probe with zero or one candidate stays on the row engine. The binder
preserves the source layout for result metadata, including empty lookups.
Projection retains the stored CLR types, nulls, aliases and source order, including
text and nested values. Integer and [DOUBLE](DoublePredicates.md) WHERE comparisons, `IS NULL`, `IS NOT NULL`, BETWEEN, AND, OR and parentheses
use the typed comparison kernels. Filter columns need not appear in SELECT.

```sql
SELECT name, amount AS total FROM items
WHERE category BETWEEN 2 AND 8 AND (amount > 100 OR amount < -100)
LIMIT 25 OFFSET 10;
```

LIMIT and OFFSET count matching rows. Each batch reads at most the number of
remaining matching rows needed for the page, so it cannot read beyond that page.
Cancellation is checked before input consumption, between records and before
publishing each buffered result. Each enumeration borrows its own numeric, record and selection buffers. Completion,
cancellation, failure and early disposal clear and return them to the pool.
Published result rows remain independent of subsequent batches.

Computed projections, unsupported predicates, ordering, DISTINCT, windows, and
percentage pagination retain their existing execution paths. Joins and general
mapped asynchronous streams keep scalar execution. Aggregate lowering remains
independent. EXPLAIN reports `scan, projection` or `scan, filter, projection`;
EXPLAIN ANALYZE also reports the number of nonempty batches.

`SqlVectorizedScanBenchmarks` compares ordinary row execution with lowered scans,
filtered projections and bounded pages using identical input and SQL.
