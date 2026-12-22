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

## Navigating a frame in a different order

Use `LAG` and `LEAD` with an argument ordering to find a neighbor by value
inside a time window. In this example the last sample has value 20. Its
previous and next values in ascending order are 10 and 30.

```sql
SELECT id, v,
       lag(v ORDER BY v) OVER w AS lower_reading,
       lead(v ORDER BY v) OVER w AS higher_reading
FROM (VALUES (1, 30), (2, 10), (3, 20)) t(id, v)
WINDOW w AS (ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW)
ORDER BY id;
```

The window determines which rows are visible. The inner ordering determines
which visible values precede or follow the current row. Ties retain window
order. Write `lag(v, distance, fallback ORDER BY k IGNORE NULLS)` to skip
null values while counting neighbors. A skipped null still has a position
among the ordered keys. A distance of zero returns the current value.
The default applies only when the requested neighbor is missing.

## Ordering ranks within a frame

`row_number`, `rank`, `percent_rank`, `cume_dist` and `ntile` accept an
`ORDER BY` inside their arguments. The `OVER` ordering and frame select the
rows, then the argument ordering ranks those rows within that frame. The
argument ordering also defines peers for `rank`, `percent_rank` and
`cume_dist`. Equal keys retain frame order for `row_number` and `ntile`.
`dense_rank` does not accept an argument `ORDER BY`.

```sql
SELECT k,
       row_number(ORDER BY score DESC) OVER w AS position,
       rank(ORDER BY score DESC) OVER w AS score_rank,
       ntile(2 ORDER BY score DESC) OVER w AS bucket
FROM (VALUES (1, 10), (2, 20), (3, 20)) t(k, score)
WINDOW w AS (ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)
ORDER BY k;
```

The `(k, position, score_rank, bucket)` results are `(1, 3, 3, 2)`,
`(2, 1, 1, 1)` and `(3, 2, 1, 1)`. The two scores of 20 are peers for
`rank`, while their positions follow frame order. A shorter frame changes the
rows used for these calculations for each current row.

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

## Row-dependent window frames

A device can report how many previous readings should contribute to its rolling total. The distance expression runs against the current source row, even when another reading has the same sort key. Each partition has its own boundaries.

```sql
SELECT id, sensor, reading,
       SUM(reading) OVER (
           PARTITION BY sensor ORDER BY id
           ROWS BETWEEN lookback PRECEDING AND CURRENT ROW
       ) AS rolling
FROM (VALUES (1, 'a', 10, 0), (2, 'a', 20, 1), (3, 'a', 30, 0),
             (4, 'a', 40, 3), (5, 'b', 100, 2)) t(id, sensor, reading, lookback)
ORDER BY id;
```

The totals in ID order are 10, 30, 30, 100 and 100. The fourth frame reaches back to the first row. The fifth reading starts a new partition.

| Unit | Meaning of an offset | Example |
| --- | --- | --- |
| ROWS | Physical positions in sorted order | `ROWS (id % 3) PRECEDING` |
| GROUPS | Sets of rows tied on all ordering terms | `GROUPS BETWEEN back_count PRECEDING AND ahead FOLLOWING` |
| RANGE | Inclusive distance on one ordering key | `RANGE BETWEEN distance PRECEDING AND 0.25 FOLLOWING` |

A short frame ends at the current row or peer group. In descending order, preceding points toward higher key values. A null RANGE key uses its peer edge for finite offsets. A boundary outside the partition clips to its edge. If the start passes the end, the frame is empty. Exclusions apply after the bounds are resolved.

Use nonnegative integral ROWS and GROUPS expressions within the signed 32-bit range. Larger constant GROUPS literals up to the signed 64-bit maximum clip to the partition. Numeric RANGE expressions accept fractional distances up to 2,147,483,647 and use decimal comparisons. For a DATE or TIMESTAMP key, use an INTERVAL column or literal. For example, `RANGE BETWEEN horizon PRECEDING AND INTERVAL 1 SECOND FOLLOWING` uses the current row's horizon and calendar-aware timestamp arithmetic. Null, negative and incompatible distances fail. Use `COALESCE(distance, 0)` when missing values should mean zero.

Fixed frames retain the forward cursor. Variable ROWS frames use position arithmetic. Variable GROUPS frames allocate one integer per input row plus an end marker and search the populated peer boundaries. Variable RANGE frames use binary search within each partition. Sliding aggregates rebuild their state when either edge retreats. Wide, frequently reversing frames can therefore cost more than a fixed rolling window. Sorting and result materialization still use memory proportional to the input.

### Window distance measurements

`WindowDistanceBenchmarks` verifies the rolling sums for 4,096 readings before measuring each query. A Windows x64 .NET 10 in-process run with four warmups and ten measurement iterations gave these results.

| Frame | Mean per query | Allocated per query |
| --- | ---: | ---: |
| Constant ROWS | 3.330 ms | 2.25 MB |
| Variable ROWS | 3.139 ms | 2.25 MB |
| Variable GROUPS | 3.370 ms | 2.27 MB |
| Variable RANGE | 3.622 ms | 2.25 MB |

The constant distance is 31 and the variable distances span 0 through 31, so the queries do different amounts of work. Reusing the peer boundary array reduced variable GROUPS allocation from 2.33 MB to 2.27 MB on this workload. These measurements cover the whole query, including materializing the results.
