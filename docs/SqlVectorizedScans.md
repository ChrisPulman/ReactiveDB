# Vectorized direct-column scans

Direct table SELECTs with column projections use batches of at most 2048 records.
An exact index probe with zero or one candidate stays on the row engine. The binder
preserves the source layout for result metadata, including empty lookups.
Projection retains the stored CLR types, nulls, aliases and source order, including
text and nested values. Boolean, integer, [DOUBLE](DoublePredicates.md) and binary text WHERE comparisons, `IS NULL`, `IS NOT NULL`, `BETWEEN`, `NOT BETWEEN`, literal `IN` and `NOT IN`, nested `NOT`, `AND`, `OR` and parentheses
use typed batch predicates where supported. Filter columns need not appear in SELECT.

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

## Integer storage

The batch engine widens `TINYINT`, `SMALLINT`, `INTEGER`, `BIGINT`, `UTINYINT`,
`USMALLINT` and `UINTEGER` to signed 64-bit lanes. This covers the entire
`UINTEGER` range through 4,294,967,295. Direct projections, group keys and
`MIN` and `MAX` results keep the stored CLR type. Nulls are tracked separately.
`UBIGINT` and wider integers still use the row engine for these reductions.

```sql
CREATE TABLE packets (channel UTINYINT, signal SMALLINT, sequence_id UINTEGER);
INSERT INTO packets VALUES (255, -91, 4294967295), (255, NULL, 7);
SELECT channel, MIN(signal), MAX(sequence_id)
FROM packets WHERE sequence_id > 0 GROUP BY channel;
```

## Boolean columns

Direct `BOOL` and `BOOLEAN` columns use 64-bit lanes containing 0 for false
and 1 for true, with a separate validity mask for SQL null. This is an internal
representation: direct projections and Boolean `MIN` and `MAX` return Boolean
values. Boolean values are not coerced into numeric arithmetic expressions.
Unsupported Boolean expressions or mixed Boolean and numeric comparisons
retain row execution.

Supported predicates include bare Boolean columns, Boolean literal and
Boolean-column comparisons, `IS [NOT] TRUE`, `IS [NOT] FALSE`, null checks,
`IN`/`NOT IN`, `BETWEEN`/`NOT BETWEEN` and combinations with `NOT`, `AND`
and `OR`. SQL three-valued logic still applies. Nulls group
together, and sorting places false before true, subject to the requested
direction and null placement. Direct Boolean columns can be grouping and
ordering keys, including alongside supported keys of other types. Global and
grouped reductions support `COUNT`, `COUNT(DISTINCT ...)`, `MIN`, `MAX`,
`BOOL_AND`, `BOOL_OR`, `SUM`
and `AVG` on Boolean columns. These reductions ignore null inputs. `SUM` and
`AVG` use false as 0 and true as 1 and return decimal results, matching the row
engine.

```sql
SELECT device_id, online, COUNT(*) AS samples,
       COUNT(DISTINCT alarm) AS alarm_states,
       BOOL_AND(alarm) AS all_alarms, BOOL_OR(alarm) AS any_alarm
FROM sensor_readings
WHERE online IN (TRUE, FALSE)
GROUP BY device_id, online
ORDER BY device_id, online;
```

Here `online` and `alarm` are Boolean columns. `COUNT(DISTINCT alarm)` counts
the non-null Boolean states observed in each group. Use `EXPLAIN` to verify
whether a particular query is lowered.

### Boolean telemetry measurements

`BooleanVectorBenchmarks` filters 8,192 readings by a stored flag, groups by
a nullable Boolean and sums the selected readings. Setup checks each path
against the independent total. These are local BenchmarkDotNet 0.15.8
in-process means on Windows 11 x64, .NET 10.0.14, with three warmups and six
measured iterations.

| Execution | Mean per query | Managed allocation |
| --- | ---: | ---: |
| Row | 743.3 µs | 36.17 KB |
| Scalar batches | 696.4 µs | 40.85 KB |
| Vector batches | 664.3 µs | 40.85 KB |

Vector batches had the lowest observed mean. Both batch paths allocated
4.68 KB more per query than row execution. Measure your query mix and device
before relying on this tradeoff.

## Small-integer telemetry measurements

`SqlVectorizedSmallIntegerBenchmarks` filters 65,536 packets by unsigned
device ID and signed temperature, then counts samples and sums humidity and
temperature. Setup verifies both the results and the selected operators.

| Execution | Mean | Managed allocation per query |
| --- | ---: | ---: |
| Row engine | 7.029 ms | 59.93 KB |
| Scalar batches | 5.005 ms | 67.74 KB |
| Automatic batches | 5.260 ms | 67.74 KB |

This Windows x64 .NET 10 BenchmarkDotNet in-process run used three warmups
and six measured iterations. Automatic batching took about 25% less time
and allocated 7.81 KB more per query on this workload.

## Membership and negation filters

A direct integer column listed above can use a nonempty list of integral literals in `IN` or `NOT IN`. A Boolean column accepts Boolean literals, a DOUBLE column accepts supported numeric literals, and a VARCHAR or TEXT column accepts quoted string literals under binary comparison. Lists can include `NULL`. Supported comparisons, null checks and membership predicates can be combined with nested `NOT`, `AND`, `OR` and parentheses. `NOT BETWEEN` selects values outside the inclusive bounds.

```sql
SELECT device_id, site, temperature FROM sensor_readings
WHERE device_id IN (1, 2, NULL)
  AND NOT (temperature BETWEEN 0.0 AND 40.0 OR site NOT IN ('north', 'west'));
```

SQL three-valued logic applies. A null input yields unknown for membership or a range comparison. An `IN` match is true even when the list also contains `NULL`; an unmatched value is unknown in that case. `NOT IN` with a null list element is false for matching values and unknown for nonmatches, so it selects no rows by itself in a `WHERE` clause. Negating unknown remains unknown. `IS NULL` can select null inputs explicitly.

DOUBLE membership follows SQL numeric equality. Values representable in the decimal comparison domain are normalized using the target runtime, while non-finite and out-of-domain floating values use the applicable floating comparison rules. Text membership is ordinal and case-sensitive. Unsupported input types, literal conversions, expressions, collations or subqueries retain the row engine. Use `EXPLAIN` to check whether a particular predicate was lowered.

## Comparisons between columns

Supported unquoted column names from the same table can be compared with `=`, `<>`, `!=`, `<`, `<=`, `>` or `>=`. Boolean pairs and INTEGER and BIGINT pairs use integer lanes. Dense integer comparisons can use SIMD. DOUBLE pairs and mixed supported numeric pairs use typed numeric lanes and retain the row engine's numeric comparison rules. VARCHAR and TEXT pairs use ordinal, case-sensitive text lanes with SQL binary ordering. Null in either operand makes an ordinary comparison unknown, so that row is not selected by the comparison alone. Unsupported types, expressions or collations use the row engine.

```sql
SELECT device_id, temperature, minimum, maximum FROM sensor_readings
WHERE temperature >= minimum AND temperature <= maximum;
```

`IS DISTINCT FROM` and `IS NOT DISTINCT FROM` also accept supported column pairs. Two nulls are not distinct, and exactly one null is distinct. `BETWEEN` and `NOT BETWEEN` can use supported column bounds, including a column on one side and a compatible literal on the other. Bounds are inclusive. A range is evaluated as the conjunction of its lower and upper comparisons under SQL three-valued logic. A false comparison can make the conjunction false even when the other comparison is unknown. Negation preserves unknown.

```sql
SELECT device_id FROM sensor_readings
WHERE temperature BETWEEN minimum AND maximum
  AND site IS DISTINCT FROM previous_site;
```

## Pattern and null-safe filters

A direct binary text column can use a quoted constant with `LIKE`, `ILIKE`, `GLOB` (also spelled `~~~`) or `SIMILAR TO`. Negation excludes null inputs. For `LIKE` and `ILIKE`, a quoted `ESCAPE` can be empty or contain one Unicode scalar. A percent sign matches zero or more scalars, and an underscore consumes exactly one.

```sql
SELECT device_id, site FROM sensor_readings
WHERE site ILIKE 'factory!_%' ESCAPE '!'
  AND device_id IS DISTINCT FROM 0;
```

This includes a site such as `Factory_12`. A null site fails the filter. A null device ID passes the second condition because it differs from zero. Use `IS NOT DISTINCT FROM` to select equal values, including two nulls. Batch identity comparisons support a direct Boolean, integer, DOUBLE or binary text column and a compatible literal on either side. Comparing to `NULL` uses the column validity mask.

The batch matcher retains candidate order and uses existing Unicode matching rules for supplementary characters. Simple ASCII patterns can use ordinal string operations. A case-insensitive prefix without surrogate code units can be folded once per query. A standalone `SIMILAR TO` expression is parsed once and evaluated without capturing matched strings. It keeps the row engine's pattern, input and operation limits. A compound predicate containing `SIMILAR TO` stays on the row engine to preserve short-circuit behavior at those limits. Dynamic pattern or escape operands, unsupported collations and malformed patterns also use row evaluation.

### Ordinal text functions in filters

`WHERE` and aggregate `FILTER` can lower `STARTS_WITH`/`PREFIX`,
`ENDS_WITH`/`SUFFIX` and `CONTAINS` when the first argument is a direct binary
text column and the second is a quoted string literal or another direct text
column. `INSTR` and `STRPOS` with those same operands can be compared with a
signed 64-bit integer literal. So can `LENGTH`, `CHAR_LENGTH`,
`CHARACTER_LENGTH`, `LEN`, `STRLEN` and `BIT_LENGTH` of a direct text column.
The supported comparisons are `=`, `<>`, `!=`, `<`, `<=`, `>` and `>=`, with
the integer literal on either side. These numeric results also support
`BETWEEN` and `NOT BETWEEN` with integer literal bounds.

```sql
SELECT site, COUNT(*) FILTER (WHERE contains(message, needle)) AS matches
FROM sensor_readings
WHERE starts_with(site, 'plant-') AND length(message) BETWEEN 1 AND 80
GROUP BY site;
```

Here `site`, `message` and `needle` are direct text columns. Length counts
Unicode scalar values, `STRLEN` counts UTF-8 bytes and `BIT_LENGTH` counts
UTF-8 bits. Positions are one-based and return zero when absent. Text matching
is ordinal. Null arguments produce unknown, which does not pass a filter, even
under negation. Parentheses, `NOT`, `AND` and `OR` can combine supported
predicates. Unsupported arguments, non-binary collations and other shapes use
the row engine. The existing dynamic-pattern limitation above still applies to
`LIKE` and its pattern operators. Regex functions do not gain lowering here.
Use `EXPLAIN` to check the selected plan.

A local BenchmarkDotNet run summed readings over 8,192 labels with
`starts_with(label, 'sensor-') AND length(label) >= 8`. The row path averaged
1.468 ms and allocated 108.98 KB per query. The vector path averaged 1.196 ms
and allocated 48.92 KB. These measurements used .NET 10 on Windows x64,
in process with five warmups and eight measurement iterations. Run
`VectorTextFunctionBenchmarks` with your workload before extrapolating.

### Local filter measurements

BenchmarkDotNet ran in process on Windows x64 with .NET 10, four warmups and ten measurement iterations. The pattern fixture materializes matching IDs from 16,384 telemetry records. The identity fixture counts matches among 65,536 rows. Each setup compares results before timing. Compare the two paths within each row.

| Filter | Row mean | Batch mean | Row allocated | Batch allocated |
| --- | ---: | ---: | ---: | ---: |
| LIKE prefix | 1.249 ms | 1.233 ms | 264.44 KB | 267.14 KB |
| ILIKE Unicode prefix | 1.883 ms | 1.581 ms | 503.14 KB | 505.88 KB |
| INTEGER IS DISTINCT FROM | 6.626 ms | 4.178 ms | 37.27 KB | 44.10 KB |
| Text IS NOT DISTINCT FROM | 4.724 ms | 4.218 ms | 41.53 KB | 48.11 KB |

The LIKE difference falls within measurement variability. The batch runs allocated more managed memory per query in all four cases. Reproduce with the `SqlPatternBenchmarks` and `SqlIdentityBenchmarks` filters on the deployment hardware before choosing a performance target.

## Computed numeric projections

Direct-table scans can also batch binary arithmetic projections, including ordered scans with supported ordering keys. Operands
may be direct integer or DOUBLE columns, numeric literals (int, long,
double or decimal), or supported nested expressions. Addition, subtraction and multiplication
use checked 32-bit integers for narrow integer inputs and INTEGER. A BIGINT
or UINTEGER operand promotes the operation to checked 64-bit arithmetic.
A DOUBLE operand or `/` division promotes that node to DOUBLE. The `//` and
`%` operators are also supported for all the batch integer widths listed above
and for DOUBLE, both in projections and computed ordering keys. The functions
`DIVIDE` and `MOD` use the same batch instructions. For example

```sql
SELECT a, (d + b) * 2 AS scaled, (b - a) / 2 AS ratio, a * 10 + 1 AS tick
FROM t WHERE k > 10 LIMIT 25 OFFSET 10;
```

Here `a` and `k` are INTEGER, `b` is BIGINT and `d` is DOUBLE. Direct and
computed outputs can be mixed, including repeated output expressions. Supported
filters and unordered paging apply in source order. The binder allows up to 64 input and operator steps across calculated outputs. Larger expressions use the row engine. EXPLAIN reports
`scan, computed projection`, or `scan, filter, computed projection` with a filter.

Integer `//` truncates toward zero and `%` returns the corresponding remainder.
When both integer operands have the same type, these operators preserve that
width in the result. Mixed widths follow the usual numeric promotion rules.
A null operand produces SQL null, as does a zero divisor with integer operands.
A signed minimum divided by negative one can overflow, while its remainder is zero. DOUBLE
operations follow IEEE floating-point behavior, including infinities and NaN
for zero divisors. With DOUBLE inputs, `//` retains fractional results.

```sql
SELECT a // b AS quotient, a % b AS remainder
FROM t ORDER BY a % b NULLS LAST;
```

In the first example, subtraction happens before floating point conversion.
This preserves small differences between large integer readings. A nested
integer operation can overflow even if the final result would fit.
The evaluator records failures in a bitmap on the first overflow. Reading
a failing projection or ordering key raises the error. Filtered rows do
not report arithmetic errors. An ordering key is evaluated for every
matching candidate, including rows later excluded from a top-N page.

### Decimal literals in projections

A sensor can report tenths of a degree as INTEGER. This query produces an
exact decimal Fahrenheit reading, including when the input spans several batches.

```sql
CREATE TABLE samples (raw INTEGER);
INSERT INTO samples VALUES (215), (-100), (NULL);
SELECT raw * 0.18 + 32.00 AS fahrenheit FROM samples;
```

The results are 70.70, 14.00 and NULL. The batch planner checks the largest
possible coefficient at each addition, subtraction, multiplication and
remainder. It uses a decimal buffer only when all intermediate coefficients
fit within 28 digits. Integer operands stay exact, including BIGINT values
above 2^53. A DOUBLE operand or division promotes the corresponding operation
to DOUBLE. With a decimal and an integer, `//` keeps the fractional quotient,
and both `//` and `%` return NULL for a zero divisor. Ordinary `/` follows
floating-point division rules.

The same computed values can be primary or secondary ordering terms, or keys
for unordered `DISTINCT` and `DISTINCT ON`. The following readings differ by
one hundredth after calibration. The first query returns the two copies of
the smallest value and the second query returns two unique values.

```sql
CREATE TABLE meter (raw BIGINT);
INSERT INTO meter VALUES (9007199254740993), (9007199254740992), (9007199254740992);
SELECT raw * 0.01 AS reading FROM meter
ORDER BY reading FETCH FIRST 1 ROW WITH TIES;
SELECT DISTINCT raw * 0.01 AS reading FROM meter;
```

The result scale is constant within each expression. The engine compares its
signed coefficient directly for up to 18 digits. Larger coefficients use a
signed leading word followed by the low 32 bits as a nonnegative integer.
Both parts use the same direction and null placement. The engine compares
both before consulting later terms, deciding ties or eliminating duplicates.

Wider arithmetic results, stored DECIMAL operands and general casts retain
row execution. The scalar and vector kernels process batches of at
most 2048 values. `SqlComputedBenchmarks` and `SqlIntegerBatchBenchmarks`
compare execution paths.

## Computed numeric predicates

On eligible direct SQL table scans, supported numeric arithmetic can also feed
`WHERE` and aggregate-local `FILTER` predicates. The same typed arithmetic
steps and 64-step limit as computed projections apply. Comparisons can use a
computed operand with a supported column, literal or another supported
computed operand. Supported null checks, `BETWEEN`, membership, and `NOT`,
`AND` and `OR` combinations retain SQL null semantics.

```sql
SELECT site, SUM(reading) FILTER (WHERE reading * 2 > 10) AS warm_total
FROM sensor_readings
WHERE device_id > 0 AND reading + 1 BETWEEN 1 AND 100
GROUP BY site;
```

Here `device_id` and `reading` are supported integer columns. If batch
arithmetic reports an error, the engine evaluates the original predicate in
selected row order. This preserves short-circuiting: an overflowing expression
that a preceding condition makes unnecessary does not raise an error, while an
overflow in an expression that must be evaluated does. An aggregate filter
only considers rows selected by the query's `WHERE`.

Explicit DOUBLE string literals such as `CAST('NaN' AS DOUBLE)` can appear on the comparison side.
Unsupported expressions, general casts, function-call operands and exact decimal
arithmetic retain row execution. A calculation beyond the supported budget
also falls back. Predicate arithmetic does not add a new `EXPLAIN` operator
label: the existing `filter` and `aggregate filter` labels still apply. Use
`EXPLAIN` to check a particular query.

### Quotient and remainder measurements

`BatchQuotientBenchmarks` materializes 4,096 rows with an INTEGER quotient,
an INTEGER remainder and a DOUBLE remainder. A local .NET 10 Windows x64
run used three warmups and six measurement iterations.

| Execution | Mean per query | Allocated per query |
| --- | ---: | ---: |
| Row | 834.3 µs | 722.41 KB |
| Scalar batch | 698.1 µs | 726.43 KB |
| Vector batch | 675.2 µs | 725.81 KB |

Both batch modes used slightly more memory and completed faster in this run.
These three operations run per lane in both modes. The timing difference
between batch modes does not demonstrate SIMD acceleration.

## Text filters and ordered pages

A direct `VARCHAR` or `TEXT` column can be compared with a quoted string using
`=`, `<>`, `!=`, `<`, `<=`, `>` or `>=` in either operand order. `BETWEEN` includes both endpoints. Equality is ordinal and case-sensitive. Ranges and extrema use SQL binary Unicode order, including supplementary characters. A comparison with a null operand yields unknown. Two adjacent comparisons on the same text column can share one scan without an intermediate selection. Use
`IS NULL` to include them. Explicit collations use the ordinary evaluator.

```sql
SELECT name, amount FROM items
WHERE name <> 'retired' AND amount > 0
ORDER BY amount DESC NULLS LAST, name ASC NULLS FIRST LIMIT 25 OFFSET 10;
```

Ordering can use one or more direct stored Boolean, integer, DOUBLE, VARCHAR or
TEXT columns, including mixed types. Each term has its own direction and null
placement. Rows equal on all ORDER BY terms are SQL peers and retain their input
order. Text keys are compared directly on retained rows. DOUBLE keys use the row
engine comparison rules, including decimal normalization within its supported domain,
and order NaN above positive infinity.

Supported computed outputs can be projected after ordering by direct stored keys. For example, with DOUBLE `temperature`, INTEGER `device_id` and TEXT `site`, this query orders by the stored keys and computes the selected output for the retained page.

```sql
SELECT site, device_id, temperature * 1.8 + 32 AS fahrenheit
FROM sensor_readings
ORDER BY site ASC, device_id DESC LIMIT 20;
```

Supported integer and DOUBLE arithmetic expressions can appear at any position in the ordering, directly or through SELECT aliases, alongside supported direct stored columns. An expression used only in ORDER BY remains an internal key and does not appear in the result. Each term can specify its own direction and null placement.

```sql
SELECT device_id, site, temperature * 1.8 + 32 AS fahrenheit
FROM sensor_readings
ORDER BY site ASC NULLS FIRST, fahrenheit DESC NULLS LAST,
         temperature / 2 ASC NULLS FIRST, device_id ASC LIMIT 20;
```

Here `fahrenheit` is a projected alias and `temperature / 2` is a hidden secondary key. Computed keys follow the numeric projection rules above and compare in the same domain as direct keys of their result type. Rows are peers only when every ordering term compares equal. Unsupported expressions and calculations exceeding the shared 64-step budget use the row engine. Use `EXPLAIN` to check the selected plan. An ordered calculated projection is reported as `sort, computed projection` or `top n, computed projection`, with `filter` when applicable.

For a bounded page without WITH TIES and with LIMIT + OFFSET less than
`int.MaxValue`, the engine scans all matching batches and uses a bounded heap to
retain the best LIMIT + OFFSET rows. The earlier `items` example retains at most 35 candidates and
skips the first ten when returning the page. Large offsets increase memory use.
Computed ordering keys for retained rows use pooled storage, with room for the retained top rows plus one candidate during comparison. EXPLAIN reports `top n` for this path.

Unbounded ordering, WITH TIES, and pages where LIMIT + OFFSET is at least
`int.MaxValue` use an in-memory `sort` instead. An ordered percentage between 0% and 100% exclusive
also sorts in memory, then applies the percentage pagination wrapper. `LIMIT 0%` returns immediately and `LIMIT 100%` uses the unbounded path. WITH TIES
includes all SQL peers at the page boundary. EXPLAIN reports `sort` for the
in-memory ordering path.

Unordered scans can apply a percentage to direct and computed projections, with or without duplicate elimination. The percentage is calculated from the complete filtered result after duplicate elimination. For example, if seven readings cover four devices, `SELECT DISTINCT device_id FROM readings LIMIT 50% OFFSET 1` skips one device and returns the next two. Decimal percentages are multiplied by the row count without rounding the literal first. For four devices, a value just below 50% returns one device even when many nines appear after the decimal point. The percentage stage counts every row and buffers only the suffix following the offset.

For unordered direct projections with integer, DOUBLE, Boolean or ordinal text keys, EXPLAIN reports
`scan, distinct, projection` or `scan, filter, distinct, projection`.
[Duplicate elimination](IntegerBatchSets.md) retains the first matching row
per key across batches. OFFSET and LIMIT apply to those rows.

Ordered DISTINCT and DISTINCT ON use the same typed key comparisons across
batch boundaries. For example, `scan, distinct, top n, projection` keeps
the best representative of each retained key for a bounded page.
`scan, distinct, sort, projection` keeps every winning key before sorting.
A filter runs before winner selection. Equal ordering values keep the
earliest qualifying input for a key. WITH TIES compares the ordering
values of the winners without using the input position to break ties.

Unsupported computed projections, predicates or ordering terms, explicit key collations and windows
retain their existing execution paths. Joins and general
mapped asynchronous streams keep scalar execution. Aggregate lowering remains
independent. EXPLAIN reports `scan, projection` or `scan, filter, projection`
for direct scans. When ordering is lowered, the plan reports, for example,
`scan, top n, projection` or `scan, filter, sort, projection`. EXPLAIN
ANALYZE also reports the number of nonempty batches.

## Grouped aggregation

Grouped aggregates can use direct Boolean, integer, DOUBLE, VARCHAR and TEXT columns as keys, including mixed types and nullable components. Supported computed integer and DOUBLE arithmetic expressions can also be grouping keys and arguments to `COUNT`, `SUM`, `AVG`, `MIN`, `MAX` and `COUNT(DISTINCT ...)`. Null key components group together. DOUBLE grouping uses the row engine comparison rules, including decimal normalization where applicable, so distinct DOUBLE values can form one group when their decimal comparisons tie. A direct text or Boolean column can feed `COUNT`, `MIN`, `MAX` and `COUNT(DISTINCT ...)` in the same scan. Boolean columns also support `SUM` and `AVG`. Direct DOUBLE columns support `COUNT(DISTINCT ...)` as well as the supported numeric aggregates.

For INTEGER `device_id`, `reading` and `active`, for example:

```sql
SELECT device_id // 10 AS device_group,
       SUM(reading * 2) AS total,
       COUNT(DISTINCT reading + 1) FILTER (WHERE active > 0) AS active_values
FROM sensor_readings
WHERE device_id > 0
GROUP BY device_id // 10;
```

The computed inputs use the arithmetic types, nulls, errors and 64-step budget
described for computed projections. The engine computes lanes in batches and records arithmetic errors in a bitmap.
Only rows selected by WHERE contribute grouping keys and unfiltered values.
A filtered aggregate reads lanes and reports arithmetic errors only for rows
that also pass its local filter.
Groups still form from all WHERE-selected rows. `EXPLAIN` reports
`scan, filter, aggregate filter, computed input, grouped aggregate` for this
lowered shape. Without grouping, `computed input` appears immediately before
`aggregate` instead.

For an IoT readings table with INTEGER `device_id`, TEXT `site` and DOUBLE `temperature`, a query can group by all three kinds of key.

```sql
SELECT site, device_id, temperature, COUNT(*)
FROM sensor_readings
GROUP BY site, device_id, temperature;
```

`COUNT(DISTINCT temperature)` uses the row engine distinct-value equality for DOUBLE rather than the decimal comparison used for grouping. Consequently values that tie for grouping may still count separately as distinct inputs. The distinct set retains one entry per different non-null value in each group.

```sql
SELECT site, COUNT(DISTINCT temperature), AVG(temperature)
FROM sensor_readings
GROUP BY site;
```

### Aggregate filters

Supported global and grouped reductions can use `FILTER (WHERE ...)` with a supported vectorized predicate. This includes `COUNT(*)`, `COUNT`, `SUM`, `AVG`, `MIN`, `MAX` and supported `COUNT(DISTINCT ...)` arguments. Filters apply to their own aggregate after the query's `WHERE` selection. Identical aggregate predicates share a selection mask within each batch. Unfiltered aggregates still consume the full `WHERE` selection, and groups remain present even when no row in a group passes a particular aggregate filter.

```sql
SELECT site,
       COUNT(*) AS samples,
       COUNT(DISTINCT temperature) FILTER (WHERE temperature > 0.0) AS warm_values,
       AVG(temperature) FILTER (WHERE temperature > 0.0) AS warm_average
FROM sensor_readings
WHERE device_id > 0
GROUP BY site;
```

Column comparisons, null-safe comparisons and dynamic `BETWEEN` bounds also work inside supported aggregate filters.

```sql
SELECT site, COUNT(*) FILTER (WHERE temperature BETWEEN minimum AND maximum)
FROM sensor_readings GROUP BY site;
```

A false or unknown aggregate filter does not contribute to that aggregate. For an empty filtered group, `COUNT` returns zero and `SUM`, `AVG`, `MIN` and `MAX` return null. `EXPLAIN` reports `scan, filter, aggregate filter, grouped aggregate` for the example when it is lowered. Without a query-level `WHERE`, the label omits `filter`. Unsupported predicates, unsupported computed aggregate arguments and unsupported reductions fall back to the row engine for the query.

Null aggregate inputs are skipped. A group with all-null aggregate inputs returns zero for `COUNT(column)` and null extrema. `COUNT(*)` counts its rows. Grouping sets and unsupported expression keys use the row engine. Unsupported aggregate arguments, aggregate filter predicates or unsupported distinct aggregates also fall back. Supported computed numeric predicates can lower as described above. `EXPLAIN` shows whether the grouped aggregate was lowered.

`SqlVectorizedScanBenchmarks` compares ordinary row execution with lowered scans,
filtered projections and bounded pages using identical input and SQL.

## Multi-key ordering measurements

`SqlVectorizedSortBenchmarks` checks every ordered output value against the row
engine before measuring. The query orders 8,192 rows by a nullable INTEGER,
a nullable DOUBLE in descending order and a unique INTEGER. The bounded
query skips 64 rows and returns 128.

| Query | Row engine | Scalar batches | Automatic batches |
| --- | ---: | ---: | ---: |
| Full sort | 1,765.52 KB | 1,458.53 KB | 1,458.53 KB |
| Bounded page | 88.20 KB | 79.48 KB | 79.48 KB |

These are managed allocations per operation on Windows x64 with .NET 10
and BenchmarkDotNet in-process, two warmups and eight 100 ms iterations.
The bounded query averaged 2.75 ms, 1.60 ms and 1.71 ms respectively.
Full-sort timing was too variable to establish a speed advantage.

## DOUBLE grouping measurements

`SqlVectorizedDoubleGroupBenchmarks` verifies counts for 8,192 readings
before measuring each execution mode. The fixture has 32 DOUBLE buckets,
four devices per bucket and 256 distinct readings overall. All three queries
count distinct DOUBLE values. The grouped queries also count rows.

| Grouping | Row engine | Scalar batches | Automatic batches |
| --- | ---: | ---: | ---: |
| DOUBLE bucket | 71.02 KB | 72.72 KB | 72.72 KB |
| DOUBLE bucket and INTEGER device | 145.75 KB | 147.64 KB | 147.64 KB |
| Global count | 30.23 KB | 32.42 KB | 32.42 KB |

These are managed allocations per query from a BenchmarkDotNet in-process
short run on Windows x64 with .NET 10. An earlier batch implementation used
a dictionary to look up each group's distinct set. It allocated 156.72 KB
for the mixed-key query in automatic mode. Indexing the sets by consecutive
group IDs saved 9.08 KB in that case. The row engine still allocated less
on all three queries. Concurrent build activity affected elapsed times,
so this run does not establish a throughput target.
