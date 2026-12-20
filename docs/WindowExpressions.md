# Window expressions in projections

Window results can appear inside scalar expressions. List indexing starts at one, so this query returns `10` for each row. The second frame contains both values and its first element is still `10`.

```sql
SELECT (list(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW))[1] AS f
FROM (VALUES (1, 10), (2, 20)) t(i, v)
ORDER BY i
```

Arithmetic can combine window results with source columns. This query returns `(1, 10, 20)` and `(2, 20, 50)` in order.

```sql
SELECT i, v, v + sum(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS adjusted
FROM (VALUES (1, 10), (2, 20)) t(i, v)
ORDER BY i
```

Ordinary columns, direct window results and expressions around window results can share a projection. You can reference a computed alias in `QUALIFY` and `ORDER BY`. To apply a window to grouped rows, put the grouping query in a derived table first.

```sql
SELECT i, row_number() OVER (ORDER BY i) AS position,
       2 * sum(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS doubled_total
FROM (VALUES (1, 10), (2, 20)) t(i, v)
ORDER BY i
```

## Row-dependent offsets

`lag` and `lead` evaluate the distance and default using the current row.
A distance of zero returns that row's value. Positive distances count backward
for `lag` and forward for `lead` within the current partition. With
`IGNORE NULLS`, a positive distance counts only non-null values.

```sql
SELECT k, lag(v, distance, -k) OVER (ORDER BY k) AS previous
FROM (VALUES (1, 10, 0), (2, 20, 1), (3, 30, 5)) t(k, v, distance)
ORDER BY k;
```

The result column contains 10, 10 and −3. The third row requests a position
outside the partition, so its own default is used. Offsets must be integral
and within 0 through 2,147,483,647. Null, negative, fractional and oversized
offsets raise a format error.

## Row-dependent bucket counts and positions

`ntile` evaluates its bucket count for each current row, using that count to
assign the row's position in the partition to a bucket. Buckets are numbered
from one. Larger buckets come first when the rows do not divide evenly.

```sql
SELECT k, ntile(buckets) OVER (ORDER BY k) AS bucket
FROM (VALUES (1, 2), (2, 3), (3, 2), (4, 3)) t(k, buckets)
ORDER BY k;
```

The `(k, bucket)` results are `(1, 1)`, `(2, 1)`, `(3, 2)` and `(4, 3)`.
The bucket count must be an integer from 1 through 2,147,483,647. Null,
zero, negative, fractional and oversized values raise a format error.

`nth_value` also evaluates its position using the current row. Its position
is one-based and must be an integer from 1 through 2,147,483,647. Invalid
values raise a format error. A valid position beyond the frame returns null.

```sql
SELECT k, nth_value(v, n) OVER
    (ORDER BY k ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS selected
FROM (VALUES (1, 10, 1), (2, 20, 2), (3, 30, 1), (4, 40, 4)) t(k, v, n)
ORDER BY k;
```

The `(k, selected)` results are `(1, 10)`, `(2, 20)`, `(3, 20)` and
`(4, NULL)`. For the last row, position 4 is valid but the frame has only
two rows.

## Ordering values within a frame

`first_value`, `last_value` and `nth_value` accept a secondary `ORDER BY`
inside their arguments. The `OVER` ordering and frame determine which rows
are eligible. The argument ordering determines the order in which those
rows are selected. Equal argument-order keys retain their order in the
frame. `IGNORE NULLS` belongs at the end of the argument list and removes
null values before selecting a position.

```sql
SELECT k,
       first_value(v ORDER BY score IGNORE NULLS) OVER w AS first_v,
       last_value(v ORDER BY score IGNORE NULLS) OVER w AS last_v,
       nth_value(v, 2 ORDER BY score IGNORE NULLS) OVER w AS second_v
FROM (VALUES (1, 10, 2), (2, 20, 1), (3, NULL, 1), (4, 40, 2)) t(k, v, score)
WINDOW w AS (ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)
ORDER BY k;
```

Every row returns `(first_v, last_v, second_v)` as `(20, 40, 10)`.
After ignoring nulls, the argument ordering is 20, 10, 40. The two rows
with score 2 retain their frame order, so 10 comes before 40.

Frame exclusions are applied before argument ordering and null filtering.
To exclude the current row, use the following window definition.

```sql
WINDOW w AS (ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE CURRENT ROW)
```

The `(k, first_v, last_v, second_v)` results are `(1, 20, 40, 40)`,
`(2, 10, 40, 40)`, `(3, 20, 40, 10)` and `(4, 20, 10, 10)`.

## Secondary ordering costs

Each ordered value function sorts its partition once and indexes the resulting
ranks. Each level of the index keeps a bit mask and a prefix count per 32 rows.
A contiguous frame needs two prefix lookups per level. Exclusions can split
the frame into two ranges plus a retained peer. Selection uses no per-row
sort buffer. The index belongs to one execution and is replaced at the next
partition.

In a Windows x64 .NET 10 in-process run of `WindowRanksBenchmarks`, a
16,384-row partition produced the following measurements. The benchmark
checks the selected ranks against independently sorted frames before timing.

| Frame size | Select from built index | Copy and sort | Allocated per selection, indexed / sorted |
| --- | ---: | ---: | ---: |
| 32 | 89 ns | 192 ns | 0 B / 152 B |
| 512 | 82 ns | 15,902 ns | 0 B / 2,073 B |

Building the rank index separately took about 0.95 ms and allocated 189 KB
for this partition. These measurements exclude SQL binding, sort-key
evaluation, initial partition sorting and result materialization.
