# Sampling rows

Use `TABLESAMPLE` on one input or `USING SAMPLE` on the combined input of a query. Both select rows before filtering, grouping and ordering. In the SQL text, place `TABLESAMPLE` after the table alias. Place `USING SAMPLE` after filtering and grouping clauses and before `ORDER BY`.

```sql
SELECT i FROM range(100000) AS t(i)
TABLESAMPLE reservoir(10 ROWS) REPEATABLE (42)
WHERE i > 100;

SELECT i FROM range(100000) AS t(i)
WHERE i > 100
USING SAMPLE 10 ROWS (reservoir, 42)
ORDER BY i;
```

A fixed-size reservoir retains up to the requested number of rows without replacement. It uses memory proportional to the number of retained rows. If the source contains fewer rows than requested, all are selected. The subsequent filter can reduce the final count.

You can sample both sides of a join and then sample the joined rows. This query selects three rows from the first input and two from the second. The cross join produces six pairs. The final sample selects four pairs, so the query returns `4`.

```sql
SELECT count(*) AS n
FROM range(20) a(i) TABLESAMPLE 3 ROWS
CROSS JOIN range(10) b(j) TABLESAMPLE 2 ROWS
USING SAMPLE 4 ROWS (reservoir, 42);
```

```sql
SELECT i FROM range(100000) AS t(i) USING SAMPLE 10% (bernoulli, 42);
SELECT i FROM range(100000) AS t(i) USING SAMPLE 10% (system, 42);
SELECT i FROM range(100000) AS t(i) USING SAMPLE 10% (reservoir, 42);
```

- `bernoulli` streams independent decisions per row.
- `system` selects or rejects blocks of 2,048 rows. This is the default for percentages. A small input may produce all rows or none.
- `reservoir` with a percentage buffers the input to calculate a fixed sample size, rounded to the nearest row. It then draws without replacement.

Use a nonnegative 64-bit seed for repeatable results with the same input order. Omit the seed to start each enumeration with fresh entropy. The generator is intended for statistical sampling.
