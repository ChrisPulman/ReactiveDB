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

Without ordering, LIMIT and OFFSET count matching rows. Each batch reads at most the number of
remaining matching rows needed for the page, so it cannot read beyond that page.
Cancellation is checked before input consumption, between records and before
publishing each buffered result. Each enumeration borrows its own numeric, text, record and selection buffers. Completion,
cancellation, failure and early disposal clear and return them to the pool.
Published result rows remain independent of subsequent batches.

## Text filters and ordered pages

A direct `VARCHAR` or `TEXT` column can be compared with a quoted string using
`=`, `<>`, `!=`, `<`, `<=`, `>` or `>=` in either operand order. `BETWEEN` includes both endpoints. Equality is ordinal and case-sensitive. Ranges and extrema use SQL binary Unicode order, including supplementary characters. A comparison with a null operand yields unknown. Two adjacent comparisons on the same text column can share one scan without an intermediate selection. Use
`IS NULL` to include them. Explicit collations use the ordinary evaluator.

```sql
SELECT name, amount FROM items
WHERE name <> 'retired' AND amount > 0
ORDER BY amount DESC NULLS LAST LIMIT 25 OFFSET 10;
```

For a bounded page ordered by a single stored INTEGER, BIGINT, DOUBLE, VARCHAR or TEXT column, the
engine scans all matching batches and retains the best LIMIT + OFFSET rows.
Equal keys keep input order. Text keys are compared directly on retained rows so the heap holds no additional string copies. DOUBLE keys use the same decimal comparison domain as the row engine and order NaN above positive infinity. The example retains at most 35 candidates and
skips the first ten when returning the page. Both ascending and descending
sorts respect explicit null placement. Large offsets increase memory use.

Computed projections, unsupported predicates, other orderings, DISTINCT, windows, and
percentage pagination retain their existing execution paths. Joins and general
mapped asynchronous streams keep scalar execution. Aggregate lowering remains
independent. EXPLAIN reports `scan, projection` or `scan, filter, projection`
for direct scans. When bounded ordering is lowered, the plan reports
`scan, top n, projection` or `scan, filter, top n, projection`. EXPLAIN
ANALYZE also reports the number of nonempty batches.

A direct text column can feed `COUNT`, `MIN`, `MAX` and `COUNT(DISTINCT ...)` in the same scan. Grouped aggregates can use any number of direct INTEGER, BIGINT, VARCHAR and TEXT columns as keys, including nullable text and mixed integer/text keys. Null key components group together. Null aggregate inputs are skipped. A group with all-null aggregate inputs returns zero for `COUNT(column)` and null extrema. `COUNT(*)` counts its rows. The distinct sets retain one entry per different non-null value in each group.

```sql
SELECT category, name, COUNT(*), COUNT(DISTINCT name), SUM(amount)
FROM items
GROUP BY category, name;
```

Here `category` is an INTEGER column, `name` is TEXT, and `amount` is INTEGER, BIGINT or DOUBLE. A single text key is supported as well. Expression keys, DOUBLE keys and grouping sets use the row engine. Unsupported aggregate arguments, aggregate `FILTER` and unsupported distinct aggregates also fall back. `EXPLAIN` shows whether the grouped aggregate was lowered.

`SqlVectorizedScanBenchmarks` compares ordinary row execution with lowered scans,
filtered projections and bounded pages using identical input and SQL.
