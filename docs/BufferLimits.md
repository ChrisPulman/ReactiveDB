# Limiting buffered query rows

Use `buffer_max_rows` to stop an individual query operator from retaining too many row positions. This session setting accepts positive integers up to 2,147,483,647, the default. It does not preallocate storage.

```sql
SET buffer_max_rows = 4096;
SELECT current_setting('buffer_max_rows');
SELECT value, default_value FROM reactivedb_settings() WHERE name = 'buffer_max_rows';

SELECT i FROM range(100000) t(i) ORDER BY i DESC LIMIT 10;
RESET buffer_max_rows;
```

The ordered query can scan 100,000 rows while keeping only the ten best candidates. Removing the LIMIT requires a full sort and exceeds the configured cap. A failure raises an InvalidOperationException naming `buffer_max_rows`. Reset the setting or narrow the query before retrying.

| Operator | Positions counted |
| --- | --- |
| Row and vectorized sorts | Matching rows retained for ordering. A bounded heap counts its prefix, including OFFSET. Replacing a candidate costs no extra position. |
| PIVOT | Each dynamic axis counts distinct non-null labels independently. Separate caps apply to grouping keys and to occupied cells across all groups. Each buffering measure counts retained inputs across its cells. Explicit IN lists are schema declarations, and the generated column limit still applies. |
| GROUP BY | One position per group before HAVING and LIMIT. Null keys participate. GROUPING SETS, ROLLUP and CUBE share one cap across alternatives, including one position per grand total even on empty input. |
| COUNT(DISTINCT …) and ordinary single-input DISTINCT reductions | One slot for each distinct group and value combination per reduction. Filters and null handling apply first. Separate reductions have independent counters. Direct counts over a unique arithmetic series can compute the answer without storing keys. |
| LIST, STRING_AGG and ordered numeric reductions | One position per retained input across groups. LIST retains nulls. STRING_AGG skips them. A DISTINCT filter charges each accepted entry once. |
| MEDIAN, MAD and exact quantiles | Each non-null value retained during a scan. A direct series calculation without a sample uses no positions. |
| RESERVOIR_QUANTILE | Positions filled across all group reservoirs. Replacements reuse existing slots. |
| LTTB | Each valid input point before downsampling. Pairs with a null coordinate are skipped. |
| MODE and ENTROPY | One slot per distinct non-null value in each group. MODE ordered by another expression retains each accepted row to resolve ties. |
| HISTOGRAM without boundaries | One slot per distinct non-null value per group, including when DISTINCT is specified. |
| HISTOGRAM and HISTOGRAM_EXACT with boundaries | Each unique boundary per nonempty group, plus one slot when its overflow bucket is used. DISTINCT also stores unique observations for deduplication. |
| Paired statistics and weighted averages | Unordered calculations stream complete pairs. DISTINCT retains unique pairs across groups. A locally ordered weighted average stores every complete pair before ordering and deduplication. |
| ARG_MIN, ARG_MAX and ranked MIN or MAX | Ranked results count slots filled across groups. Replacements reuse slots. Scalar selection keeps just its winner. DISTINCT tracks every unique accepted pair even when it loses the ranking. |
| Materialized CTEs | All rows in one definition when first read. Repeated references replay the same buffer. Unused definitions and safely streamed NOT MATERIALIZED inputs need no replay storage. |
| Subqueries | ARRAY retains every element, including nulls. Indexed IN, NOT IN, equality ANY and inequality ALL retain distinct non-null keys. Null presence and extrema use fixed state. EXISTS stops after one row. |
| Recursive CTEs | The next generation and persistent history each have their own cap. Mutually recursive members share each cap. UNION keeps distinct rows in history. USING KEY keeps one history entry per key. UNION ALL stages every candidate in the generation, including repeated keys. |
| Ordered aggregate output | Completed groups retained for ordering, counted separately from grouping keys. |
| SELECT DISTINCT and DISTINCT ON | One slot per distinct key, including keys skipped by OFFSET. An ordered page using the bounded winner heap retains at most OFFSET plus LIMIT keys. Replacements reuse a slot. |
| UNION | One slot per distinct aligned row from either input. UNION ALL streams without a duplicate index. |
| INTERSECT and INTERSECT ALL | One slot per distinct right-side key. Repeated occurrences share a counter for ALL. |
| EXCEPT | Right-side keys plus distinct left-side keys already emitted. EXCEPT ALL stores only right-side counts. |
| Equality joins | Each retained right row, including duplicates. Unmatchable null keys count only when right-side output must preserve them. |
| Equality SEMI and ANTI joins | Distinct matchable right keys. Repeated probes and duplicate right keys consume no additional positions. |
| ASOF joins | Each indexed right row, plus unmatchable rows when unmatched right output is requested. |
| CROSS and general predicate joins | All right rows before the first probe. POSITIONAL joins stream both inputs. |
| UPDATE FROM and DELETE USING | Direct single-column and compound equality lookups retain the first source row per matchable key. General scans and joins evaluated with nested subqueries retain all source rows. |
| Window projection | Input rows after filtering, before window evaluation and QUALIFY. |
| Fixed reservoir | Actual slots filled, up to the requested size. |
| Percentage reservoir | All input positions before the shuffle, except the streaming 0% and 100% paths. |
| MERGE INTO | Every source row, including repeated keys and nulls, before applying changes. Write staging is separate from this source limit. |
| [Partitioned COPY TO](sql-copy.md#directory-output) | One position per input row across all partitions. The writer groups rows before creating data files. |
| Unpartitioned Parquet COPY TO | All rows, only when a column has no declared type that Parquet can store. Declared columns, including every EXPORT DATABASE table with storable types, stream. The check precedes replacement of the destination file. |
| Percentage LIMIT | Completed rows after OFFSET. The percentage still uses the full count. An upstream sort has its own cap. |

A streaming DISTINCT, UNION or EXCEPT can emit earlier rows before a later key exceeds the cap. An unordered DISTINCT with a small LIMIT can stop before reaching that key. Ordered DISTINCT ON evaluates all candidates before choosing winners. Set keys use the same null equality and text collations as the query.

For example, with a cap of two, input pairs (A, 1), (B, 1), (B, 2) fit a global COUNT(DISTINCT value) because there are two values. Grouping by the first column requires three distinct entries and exceeds the cap.

A recursive UNION ALL that produces a single row per generation can run for many generations at a low buffer limit. UNION keeps prior rows for duplicate detection and can hit the history cap even with narrow generations. Updating an existing key uses its original history slot. The separate recursive_max_rows and recursive_max_bytes settings still count candidates before duplicate elimination and replacement. Rows streamed before a later overflow remain visible to the consumer.

Each operator applies the limit independently. A bound query retains the setting across deferred enumeration and replay. Other sessions keep their own settings. Bernoulli and system sampling stream decisions without retaining an input buffer.

This is a row count. Row widths, temporary workspaces, vector batches, join metadata, specialized states such as approximate sketches and other operators can add memory. This setting does not cap total process memory or cause an operator to spill.

## Temporary storage for ORDER BY

Set `query_memory_bytes` to a positive 64-bit byte count to enable bounded sorting for ordinary SELECT queries that require a complete sort, including `FETCH … WITH TIES`. `memory_limit` is an [alias](SessionSettings.md#byte-sizes), and sizes such as `'128MB'` are accepted. The default is `9223372036854775807`, which keeps the original in-memory plans. The byte budget accounts for retained sort entries and merge workspace using conservative estimates. `buffer_max_rows` still applies as a separate limit. A sort entry too large for the merge workspace fails with a resource error.

`query_spill_bytes` sets the maximum live spill file bytes per enumeration and defaults to 1 GiB. `query_spill_directory` takes a quoted absolute path and defaults to the operating system's temporary directory. A query creates its own temporary directory only when writing a run. On Linux and macOS, only the current user can read it. On Windows it inherits the access rules of the configured directory, and each file is opened exclusively and deleted when it closes. Both settings are captured with the statement. `RESET` restores each default.

Runs carry an ownership header and checksums. The sorter reads at most two runs at once during merge and deletes temporary files when the consumer finishes or disposes the enumeration, including after cancellation or a read or write failure. The byte budget applies to spill-capable sort work, independent of the process's total memory use. It does not include the 4 KiB buffer of each open run.

`EXPLAIN` labels the selected sort `spill-capable`. With a finite byte budget, `EXPLAIN ANALYZE` reports `peak_reserved_bytes` and `spill_bytes_written`. Spill traffic counts all completed writes, including intermediate merges. Arbitrary application objects require a supported encoding to participate in a byte-budgeted full sort.

## Temporary storage for grouping, DISTINCT and set operations

A finite `query_memory_bytes` enables packed spill blocks for grouped reductions, output `DISTINCT` and `DISTINCT ON`, and the five set forms that retain keys. `UNION ALL` streams both inputs. Set operations compare aligned and promoted values and keep the row engine's duplicate counts and encounter order. Ordered DISTINCT uses stable external sorting before choosing the first row for each key. It applies the offset, row limit and boundary ties to the unique rows.

Spill-capable grouped reductions include `COUNT`, `SUM`, `AVG`, scalar `MIN` and `MAX`, `FIRST`, `LAST`, `ANY_VALUE`, `BOOL_AND`, `BOOL_OR`, variance, standard deviation, `SEM`, correlation, covariance, regression and weighted averages. `SUM_NO_OVERFLOW`, `MEAN` and `ARBITRARY` use their corresponding spill-capable reductions. Each group's inputs are replayed in encounter order. A single nonempty grouping set with every key can spill.

Other grouping sets, grouped projections with volatile expressions, and grouped reductions outside that list raise a `query_memory_bytes` error. Unsupported reductions include

- Aggregate-local `ORDER BY` and aggregate `DISTINCT` modifiers.
- Collection and string aggregation, including `LIST`, `ARRAY_AGG`, `STRING_AGG`, `GROUP_CONCAT`, `LISTAGG`, and the JSON and VARIANT group functions.
- Ranked `MIN` and `MAX`, value-associated extrema such as `ARG_MIN` and `MAX_BY`, and `LTTB`.
- `MEDIAN`, `MAD`, `MODE`, `ENTROPY`, `HISTOGRAM`, `HISTOGRAM_EXACT`, exact and approximate quantiles, `APPROX_COUNT_DISTINCT`, and `APPROX_TOP_K`.
- `COUNTIF`, `COUNT_IF`, `DECIMAL_AVERAGE`, `FSUM`, `SUMKAHAN`, `KAHAN_SUM`, `FAVG`, `PRODUCT`, `GEOMEAN`, `GEOMETRIC_MEAN`, `SKEWNESS`, `KURTOSIS`, `KURTOSIS_POP`, and bitwise aggregates.

The spill codec supports common scalar SQL values, enum values of a type in the catalog, arrays and row records. A retained key, grouped input or result that exceeds its spill workspace fails with a memory-limit error. A statement that exhausts the disk quota fails with a `query_spill_bytes` error. The row-count limit also applies. Grouped consumers that request a materialized result retain the final result rows.

### Retained aggregate inputs and membership sets

Aggregates without `GROUP BY` that keep inputs, including `MEDIAN`, `COUNT(DISTINCT …)`, `STRING_AGG` and `LIST`, share the statement’s `query_memory_bytes` account with the keys of `IN (subquery)`. A retained entry costs 96 bytes for collection storage plus its logical payload, including nested values. Duplicate keys in a set consume one entry. A separate locale index reserves its own entries. The row cap `buffer_max_rows` still applies.

These operators raise a `query_memory_bytes` error when a reservation fails. They do not spill. Completed reductions release their input storage. A correlated membership set releases the previous set before reading its replacement.

## Temporary storage for joins

An `ORDER BY` or supported `GROUP BY` above a join uses the same query account. Sort runs use the space left by concurrent operators. Spill frames preserve both input rows, including missing sides of outer joins and the column bindings from earlier joins. The complete pair and its keys must fit the receiving operator's row limit.

With a finite `query_memory_bytes`, a join keeps its right input in memory for up to an eighth of the budget. A larger input moves to packed spill blocks. This covers INNER, LEFT, RIGHT, FULL, SEMI and ANTI joins, with equality keys or any other condition. Pairs keep the order of the row engine, including unmatched rows. INNER and LEFT joins `ON` one INTEGER or BIGINT key use a separate [partitioned batch path](vectorized-execution.md) when the right input has only integer columns.

Equality keys that spill are sorted by hash, and each left row reads only the blocks that can hold its key. `USING` and `NATURAL` joins on several columns use this form. Other conditions, including `ON a.x = b.x AND a.y = b.y`, read the whole right input for each left row, so they can be slow once that input spills. SEMI and ANTI joins on equality keys store distinct keys only, and `buffer_max_rows` counts those keys.

Each stored row must fit in 1/128 of the budget, and in the merge workspace when the join has equality keys. A row that is too large, or an exhausted budget, raises an error that names `query_memory_bytes`. Maps, variants, tagged unions, tuples and application values work in memory but cannot be spilled. LATERAL, ASOF and POSITIONAL joins stay on the row engine and are not charged to the budget.

`EXPLAIN` reports `join` as `packed key join`, `packed predicate join` or `row`.

## Temporary storage for window projections

With a finite `query_memory_bytes`, a projection that shares one window specification can sort its inputs into packed runs and replay one complete partition at a time. The frame engine sees every peer in the partition and supports `ROWS`, `RANGE`, and `GROUPS`, frame exclusions, and `IGNORE NULLS` and `RESPECT NULLS` on eligible value functions. `QUALIFY` runs after the window. Output runs restore encounter order or the requested visible `ORDER BY`, including ties. The row limit still counts matching rows before `QUALIFY`.

Unfiltered `COUNT(value)`, `SUM`, `AVG`, scalar `MIN`, and scalar `MAX` over declared `INTEGER` inputs use integer batches for fixed `ROWS` frames that include the current row and have no exclusion. Other supported frames use the row frame engine inside each partition. With no byte limit, window projections use the original in-memory path.

A finite limit raises a `query_memory_bytes` error for multiple window specifications, hidden final sort keys, output `DISTINCT`, volatile expressions, and sources without a supported spill representation. Unsupported calls include `FILL`, functions with aggregate-local or function-local ordering, `DISTINCT` reductions, and window reductions other than `COUNT`, `SUM`, `AVG`, scalar `MIN` and scalar `MAX`. This includes collection, string, JSON and VARIANT aggregates, ranked or associated extrema, approximate aggregates, distribution statistics, frequency tables and bitwise reductions.

Each complete partition must fit its byte allowance, including its keys, inputs, output slots and frame workspace. When grouping precedes windows, the completed groups also occupy charged memory. Nonempty window results use packed temporary storage and can exhaust `query_spill_bytes`. `EXPLAIN` reports `window_execution` as `row`, `integer-batch-spill`, `partition-spill` or `memory-limit-error`.

## Avro input limits

Avro readers accept at most 64 MiB per encoded block, decompressed block, byte sequence, UTF-8 string or schema. A block contains at most 1,000,000 records. Arrays, maps, metadata and schema field or union lists each accept at most 1,000,000 entries, and nesting is limited to 64 levels. Deflate, Snappy and Zstandard decoding enforce the decompressed block limit. Zstandard also limits its decoder window to 64 MiB.

Decoded containers share a cumulative materialization allowance per block equal to the smaller of 64 MiB and the larger of 8 KiB or 1,024 times the actual decoded byte count. Records and map entries charge a conservative 128 bytes per record or entry, record fields charge 128 bytes each, and arrays charge 24 bytes per entry for builder and final array storage. Nested byte-delimited collections and reader default expansion share their enclosing allowance. These estimates bound container amplification, including arrays of records that consume no wire bytes. Total process memory can be higher.

The reader checks available decoded bytes before allocating fixed, string or byte values. Container payloads are read incrementally in chunks of at most 8 KiB, so truncated nonseekable inputs cannot allocate the declared payload size. Invalid counts, impossible length prefixes and exhausted materialization allowances raise `InvalidDataException`. Truncated fixed-width scalars and framing can still raise `EndOfStreamException`. A streaming reader can yield earlier records before a later record exhausts its block allowance.
