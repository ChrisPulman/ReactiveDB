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
- `reservoir` with a percentage buffers the input to calculate a fixed sample size, rounded to the nearest row. It then draws without replacement. This method retains all input positions in pooled blocks of 256 rows until the draw begins. A consumed block is cleared and returned to the pool. Use a fixed-size reservoir to bound retained rows on a large stream.

Use a nonnegative 64-bit seed for repeatable results with the same input order. Omit the seed to start each enumeration with fresh entropy. Correlated equality probes enumerate sampled inputs again for each outer binding, including samples on either side of an inner join. A seed keeps repeated scans reproducible for the same input order. The generator is intended for statistical sampling.

## Seeded sampling sequence v1

Repeat a sample with the same seed, input order, sampling method, size and
block boundaries. The seed ranges from 0 through 9223372036854775807.
A different scan order, parallel partitioning or physical layout can change
which rows occupy the selected positions. A final ORDER BY sorts the selected
rows after sampling.

The v1 sequence starts a SplitMix64 stream at the supplied seed. Bernoulli
uses one decision per row. System uses one per 2,048 rows, including a final
partial block. A percentage strictly between zero and 100 is converted to
an unsigned threshold by taking the floor of `percentage × 2^128 / 100`.
Compare the first word with the upper 64 bits. Only an exact match with a
nonzero lower threshold consumes another word. A draw equal to the threshold
is excluded. This fixes boundary decisions that earlier floating-point
conversions could round to zero or one.

A fixed-size reservoir fills its slots in input order, then draws a uniform
index below the count seen so far for each additional row. Replace the slot
only when that index fits the reservoir. A percentage reservoir draws from
the remaining suffix of the buffered input using a partial Fisher-Yates
shuffle. Both methods use multiply-high mapping with rejection of the
incomplete interval.

For `range(16)` and seed 42, a 50% Bernoulli sample selects positions
1, 2, 3, 4, 6, 8, 10, 11 and 15. A four-row reservoir selects 8, 6, 10 and
14 in slot order. A 25% reservoir selects 11, 3, 5 and 7 in draw order.
These positions describe the sampling operator. Use ORDER BY when the
application requires a particular final result order.
