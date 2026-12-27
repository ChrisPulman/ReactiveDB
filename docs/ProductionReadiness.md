# Production readiness

ReactiveDB remains under development. Production readiness requires evidence for every open release blocker below, including the full engine scope already requested for this project. Passing coverage alone does not establish correctness, durability or operational suitability.

The blocker tables list open work only. Use separate worktrees and agents for independent tasks. Group related changes into larger PRs so they share a CI run. Remove a task only when its acceptance conditions pass for the reviewed implementation and its PR records the evidence. Preserve task identifiers in PR descriptions and commit messages so Git history supplies the completion record. Do not renumber remaining tasks. Split a large task into individually testable follow-up tasks before implementation and retain its original scope until all follow-ups are verified.

## Status on 24 December 2026

**Five requirements remain open.** R14, R15, R18 and R19 are active engineering
work. R25 is deferred. The other 20 requirements have closed tracking issues,
but the integrated release candidate still needs a fresh review of R01–R24.
Issue counts measure tracking status, not the percentage of product functionality delivered.

**R18 ordered duplicate elimination.** Typed scans now select ordered
`DISTINCT` and `DISTINCT ON` representatives across batches. A finite
page retains at most the requested limit plus offset when that sum fits
below the signed 32-bit maximum. Ties and nontrivial percentages require
the complete set of winners. Explicit key collations still use the row
engine. See [ordered winner pages](IntegerBatchSets.md#ordered-winner-pages).

**R14 parser verification on Windows x64.** Table creation and projection
aggregate detection now scan the input directly. On each of .NET 10 and
.NET 11, three rounds of six simultaneous cold starts passed. Each round
launched three recovery probes and three isolated logarithm tests. The
full suite also passed at `DOTNET_PROCESSOR_COUNT=6` with 18,668 tests per
target and complete measured line and branch coverage. Other SQL matchers
retain their timeouts. Repeat these checks on the release platforms.

**R14 VALUES ingestion, 25 December 2026.** Plain unsigned integer fields
and single-quoted payloads followed by a field boundary bypass the regular
expression matcher. Escaped quotes, newline concatenation and arithmetic
retain the general grammar. On Windows x64 the process-kill drill passed
40 rounds with seed 326 on each of .NET 10 and .NET 11. It verified every
acknowledged result and published file. The Intel macOS runner that reported
the original timeout still needs to confirm the fix.

**R14 [operator row limits](BufferLimits.md), 24 December 2026.** The integration
branch applies per-operator row limits to compact and general set keys, bounded
DISTINCT ON pages, retained equality join rows and pooled percentage pages.
PIVOT also limits discovered domains, groups, occupied cells and retained measure
inputs. Each replay starts with fresh category and budget state.
Materialized CTEs, array and membership subqueries, MERGE and nested write sources
and Parquet schema inference now observe the cap. Tests verify that failed source
scans preserve the original table and existing Parquet file.
UNPIVOT retains expression declarations for empty results and aligns structured
fields by name. Tests cover grouped structs and maps containing nullable lists.
[Pivoted reductions](ReductionSchemas.md#pivoted-reductions) preserve typed
measure schemas and explicit comparison policies in fixed and discovered layouts.
Unbounded scans use 64-bit allowances. Boundary tests check percentage arithmetic above 2,147,483,647 rows without materializing that input. Correlated equality probes preserve sampled sources for each binding.
On Windows x64 with base `15927a8ff` the Release builds passed with zero warnings and the Native AOT
smoke executables exited successfully on both targets. Each ReactiveDB.Tests run
passed 20,664 tests with no skips, including SELECT-05 percentage precision and
block disposal and SELECT-06 [seeded sampling](Sampling.md#seeded-sampling-sequence-v1).
Cobertura covered all 53,691 lines and 42,131 branches on .NET 10 and all
53,489 lines and 42,303 branches on .NET 11 across measured assemblies.
Repeat verification after integration and on the other release platforms.
Query-wide byte accounting and spill remain open.

The [percentage page benchmarks](PercentLimit.md#buffer-measurements) show a
large allocation reduction and a time cost when the offset skips most rows.

R14 [compound mutation keys](QueryConformanceInventory.md#compound-mutation-keys)
cover updates, deletes and merges on multiple source and target columns.
The indexed path retains independent null policies, source order and
duplicate checks. General predicates continue to use the scan path.

The R14 [query conformance inventory](QueryConformanceInventory.md) now covers
typed array subqueries, checked recursive conversions, binary keys, direct
outer-join metadata and prepared reshaping. R14 also covers recursive map
key and value promotion across sets, conditional expressions, positional
VALUES and map concatenation. Tests check keyed recursion, duplicate counts,
grouping, window partitions and recovery. Volatile
recursive definitions share evaluations and support lazy replay. Mutually recursive
members reconcile common types with checked conversions. Virtual
[generated columns](GeneratedColumns.md) support dependency ordering, constraints,
indexes, transfers, schema changes and recovery. `STORED` is rejected. Persistent
named types support ordered enums, aliases, structural records, dependency-aware
removal and recovery. `USING KEY` recursion and eligible joins now respect
`query_memory_bytes` and can spill to disk. R18 remains open pending combined
verification. See the [R18 qualification report](readiness-audit/R18-qualification.md).

[Shell and diagnostics](ShellAndDiagnostics.md) documents bounded logging without
statement values, explicit environment grants, transactional imports and one-shot
output. SQL table identities survive journal replay and checkpoint recovery. The
separate shell also produces a diagnostic bundle without statement text, values
or secrets. Every CI platform runs 11 portable faults and verifies reopened data
in three checkpoint formats. The real full-volume recovery drill runs on Linux.

R14 [tagged unions](TaggedUnions.md) retain member declarations through
conditional expressions and set operations. Readers can request an inactive
declared member and receive SQL NULL. An unknown member on a non-null union
remains an error. Tests distinguish null unions from null payloads and check
nested promotion, empty result schemas, journal replay and checkpoint recovery.

R14 [view descriptions](ShowCatalog.md) now retain literal and explicit cast
types through aliases, attached catalogs and database recovery. Chained views
still resolve their sources against the current catalog. Only standalone
declarations are cached. Join views resolve declared types from catalog metadata
without reading source rows, also after recovery. Metadata for expressions
without static declarations remains incomplete.

[Schema recovery](durability.md#schema-recovery-and-sql-field-scanning) uses a
forward scan for quoted and nested field separators. Windows x64 passed 40
process-kill rounds per framework. Cross-platform verification remains open.

The transaction review adds [opt-in write retries](WriteRetries.md) for TXN-13.
Tests exercise concurrent publication, cancellation, retry exhaustion, durable
reopen and failure after rename. The callback runs again only when its own
snapshot loses a publication race. This evidence covers the retry policy
within the wider R01–R24 review.

| Requirement | Evidence available | Work still needed |
| --- | --- | --- |
| R14 | [PR #613](https://github.com/ChrisPulman/ReactiveDB/pull/613) added prepared statements, session variables, extended string literals and lateral calendar series. [Catalog discovery](pragma-table-discovery.md) includes composable table listings, database aliases, version and platform queries. New cases cover explicit aggregate `ALL`, [row-dependent window offsets, ordinals and bucket counts](WindowExpressions.md), and secondary ordering for frame values, [ordered navigation](WindowExpressions.md#navigating-a-frame-in-a-different-order) with `LAG` and `LEAD`, and [frame-relative ranking](WindowExpressions.md#ordering-ranks-within-a-frame) with `ROW_NUMBER`, `RANK`, `PERCENT_RANK`, `CUME_DIST` and `NTILE`. [Connection-local attachments](Attachments.md) support local files, borrowed handles, cross-catalog joins, catalog selection and single-catalog mutations. [Repeated inputs](SqlExtendedLiterals.md#repeating-values-per-input-row) support correlated counts and per-input ordinality. A transaction can write to only one database (approved limit D4). | Complete [SQL conformance](SqlConformance.md) cases for catalog commands, aggregate and window syntax, and recursive query semantics, including errors and resource limits. |
| R15 | [PR #611](https://github.com/ChrisPulman/ReactiveDB/pull/611) added time-zone-aware bucketing and list comprehensions. [PR #616](https://github.com/ChrisPulman/ReactiveDB/pull/616) covers unsigned 128-bit and arbitrary-precision integer handling. [Extended numeric functions](ExtendedIntegers.md) now cover rounding, divisors, combinatorics, magnitude bit counts, exact integer histogram boundaries and variance of closely spaced wide counters. [Collation tests](native-text-collations.md) cover lateral joins and correlated equality lookups. [Tuple and union columns](tuple-union-columns.md) support typed writes, structural keys and recovery. [Aggregate and window schemas](ReductionSchemas.md) cover typed empty and all-null results and wide decimal totals. | Finish the [type and function inventory](TypeFunctionConformanceInventory.md), including collation propagation across joins, nested result inference, and persistence checks. |
| R18 | [Integer batches](SqlVectorizedScans.md#integer-storage) cover signed 8–64-bit and unsigned 8–32-bit columns, including grouping, filtered reductions and ordering. [PR #612](https://github.com/ChrisPulman/ReactiveDB/pull/612) added null filters, grouped DOUBLE reductions and integral distinct counts. [PR #617](https://github.com/ChrisPulman/ReactiveDB/pull/617) added [ordinal text filters and bounded integer ordering](SqlVectorizedScans.md). The batch engine now supports binary text ranges, text counts and extrema, text distinct counts and [mixed-key ordering](SqlVectorizedScans.md) over integral, DOUBLE and ordinal text columns. Bounded pages retain a prefix. Full ordering, peer expansion and ordered percentages use an in-memory sort. With a finite `query_memory_bytes`, a full sort can [spill checksummed runs](BufferLimits.md). The same budget enables spill for supported grouped reductions, DISTINCT and set operations, and partitioned batch builds for inner and left joins on one integer key. `EXPLAIN` names the join path. Supported windows and non-keyed recursive queries also use packed spill under that budget, and fixed INTEGER ROWS frames and aligned INTEGER set keys use batches. Direct integer and ordinal text keys can now be grouped together. [Temporal batches](vectorized-execution.md#calendar-and-timestamp-batches) cover DATE and TIMESTAMP filters, grouping, distinct values, extrema and ordering. The [grouping tests](../tests/ReactiveDB.Tests/SqlVectorizedMixedKeysTests.cs) compare scalar and vector execution with the row engine. | Verify the remaining [operator matrix](vectorized-execution.md), including computed projections, joins on other keys and payloads, computed sort keys, other windows and keyed recursion. Measure allocations, cancellation and spill behavior against the row engine. |
| R19 | [Server integration tests](ServerProviderTests.md) exercise PostgreSQL, MySQL and SQL Server LocalDB transactions and live reads. [Real SQLite provider tests](SqliteProviderTests.md) exercise live reads, batch rollback, savepoints and metadata against isolated in-memory databases. [PR #611](https://github.com/ChrisPulman/ReactiveDB/pull/611) added Parquet schema controls and Arrow batch reads. [PR #615](https://github.com/ChrisPulman/ReactiveDB/pull/615) added Arrow IPC dictionaries and managed batch exports. [Parquet field-ID projection](parquet-field-identifiers.md) supports scalars, structs, repeated elements and nested lists and maps. Guarded streams check that selecting keys or values alone skips the other chunks. [Bounded Parquet imports](parquet-atomic-import.md) charge selected row groups, physical values and expanded pages before publishing one table version. [Avro interchange](AvroInterchange.md) now covers asynchronous object container export, including maps, enums, fixed fields and nested records with uncompressed, raw DEFLATE, Snappy or Zstandard blocks. | [Full-text ranking](SqlFullText.md#ranking-and-field-selection) supports indexed field subsets, saturation, length normalization and query connectives. Index creation can snapshot a one-column stopword table. Complete the remaining [interchange and extension cases](InterchangeInventory.md), including schema fidelity and malformed input across platforms. |
| R25 | [PR #607](https://github.com/ChrisPulman/ReactiveDB/pull/607) provides telemetry batching and committed snapshot caching. | Before starting release acceptance, verify R01–R24 in full. Include concurrent ingestion and recovery, SQLite access and migration, cache consistency, and secure multi-client links in the deployment review. |

### HTTP object reads and publication (R19)

[ReactiveDB.Http](HttpObjects.md) supports explicit version-checked reads and bounded sequential fallback for async stream readers. Staged writes create a separate completion manifest after uploading the data. ListObjectsV2 supports scoped page URLs, bounded pagination, key globs and version-checked opens. SQL URL access remains open.

### Iceberg row deletes (R19)

[Snapshot scans](IcebergHistory.md) apply v2 position deletes by partition, path, physical row and data sequence. The schema-aware overload applies equality deletes using a caller-supplied mapping from field IDs to column paths for each physical file. Descriptor-only traversal still rejects delete manifests. Decimal comparisons preserve up to 38 digits across physical encodings. Timestamp comparisons preserve nanosecond precision and distinguish UTC instants from wall clocks. Automatic field mapping across formats, ambiguous writer time zones and v3 deletion vectors remain open.

### CSV dialects (R19)

[CSV escaping](CsvEscape.md) supports a distinct escape character in typed
streams, SQL stream queries, rooted files and both directions of COPY. IO-03
passes its acceptance case. Newline, strict mode, decimal separator,
`allow_quoted_nulls`, `auto_type_candidates`, multi-character delimiters and sniff
output are not available. Host-granted HTTP uploads from SQL publish a completion
manifest after accepting the data object. Rooted CSV
queries also accept column type overrides, output names, comments, date layouts,
`force_not_null` and opt-in dialect detection. See [SQL file queries](SqlFileQueries.md).

### Workbook definitions and adapter capabilities (R19)

[Defined-name discovery](ExcelCapabilities.md#reading-a-defined-range) preserves workbook and local scopes, visibility and expressions. Static references can stream a single sheet-qualified absolute rectangle. Computed names and external references remain metadata only. The [interchange inventory](InterchangeInventory.md) links capability matrices for Excel, Avro, ORC and geospatial data. R19 remains open for SQL file scans, protocol coverage and the other listed gaps.

### Worksheet ranges (R19)

[Excel range scans](ExcelRanges.md) support inclusive A1 rectangles and single cells on the first or a named worksheet. Missing cells and rows retain their coordinates. Value conversion is limited to selected cells and the scan stops at the final requested row. Typed scans decode temporal number formats and explicit ISO dates. General style rendering, formula evaluation and SQL workbook scans remain open.

### Structured worksheet tables (R19)

[Excel table discovery](ExcelTables.md) resolves internal table parts in workbook order. Raw and typed streaming preserve sparse data rows and exclude header and totals rows. Tests exercise non-seekable streams, package path validation and cancellation. Export streams one structured table per configured worksheet with generated headers, column metadata and an auto-filter. Multiple tables on a single output sheet, formula evaluation and SQL source integration remain open.

### Integer telemetry statistics

R18 [integer batch statistics](IntegerStatistics.md) calculate variance, standard deviation,
covariance and linear regression over borrowed buffers and asynchronous streams.
Tests compare independently masked and selected pairs with scalar results and exercise
cancellation, buffer reuse and exact partition merges. Signed and unsigned columns and [arithmetic arguments](IntegerStatistics.md#arithmetic-arguments) with integer results through 32 bits support grouped and global SQL dispersion and paired reductions with
outer and aggregate filters. Tests cover sparse keys, filtered pairs, large offsets, unsigned products beyond Int64 and pooled state growth across scan batches. [Weighted averages](WeightedAverage.md) use compensated batch reductions for integer and DOUBLE arguments with shared aliases and independent masks. Wider dispersion and regression reductions remain open under [#335](https://github.com/ChrisPulman/ReactiveDB/issues/335).

### Wide numeric rounding (R15)

`CEIL`, `CEILING` and `FLOOR` preserve `BIGINT`, `UBIGINT` and `HUGEINT`
values beyond the exact integer range of `DOUBLE`. For example,
`even('9007199254740993'::BIGINT)` returns `9007199254740994`. Negative
odd values round away from zero. Results outside the integer type raise
an overflow error. Decimal `EVEN` uses fixed-point arithmetic and can carry
into the wider SQL decimal representation.

For typed nulls and empty tables, `TRUNC` keeps the integer input type.
`ROUND` and its midpoint variants promote unsigned integers through 32 bits
to `BIGINT` and `UBIGINT` to `HUGEINT`. Other integer widths stay unchanged.
The wider type and function review remains open under [#332](https://github.com/ChrisPulman/ReactiveDB/issues/332).

### Telemetry interpolation

R15 [nested conversion diagnostics](TypeFunctionConformanceInventory.md#nested-conversion-diagnostics)
identify failing structure fields, active union members, tuple positions and
ordered map entries, including lists and fixed arrays inside those targets.
Shape failures also identify the target container for unknown union tags, extra
or duplicate structure fields and incompatible inputs. Messages omit source
names and values. Invalid decimal declarations fail at binding. Broader type
conformance remains open.

R15 [FILL](fill.md) supports temporal values, wide integers and exact decimals.
The partition index keeps stable row offsets and skips sorting ascending anchors.
R14 [recursive work limits](RecursiveLimits.md) cover ordinary, keyed and mutually recursive queries (SELECT-15). Candidate, generation and logical byte limits apply before duplicate elimination and replacement. Physical memory accounting and spill for retained recursive state remain open.

R14 window predicates can use unprojected source columns alongside visible
aliases in QUALIFY. Tests cover duplicate timestamps, precision, extrapolation,
overflow, cancellation and ordering after filtering. These cases leave both
broader conformance reviews open.

### Compressed text transfers (R19)

[Compressed COPY](TextCompression.md) handles gzip and Zstandard for CSV and
JSON. Tests cover per-file decoded byte ceilings, concatenated members,
cancellation, damaged trailers and atomic publication. IO-13 is
implemented. [HTTP COPY](SqlIntegration.md#http-file-queries-and-copy) supports
create-only publication with a host-configured completion manifest.

### ORC metadata and dates (R19)

The [ORC metadata reader](OrcMetadata.md) exposes writer information, type attributes, binary application metadata and file-level column statistics. An indexed Apache ORC Java 2.3.1 fixture verifies mixed-calendar dates, nested column statistics and nullable values. Statistics remain advisory. Row-group pruning and broader cross-writer validation remain open.

### ORC LZO decoding (R19)

The [managed LZO1X reader](OrcInterchange.md#lzo-compression) validates each chunk independently within the existing ORC decoded limits. Tests include matched copies, malformed streams, nested values and an independent Apache ORC stripe with 512 nullable sensor records. LZO export remains open.

### Avro indexed scans (R19)

[Seekable Avro block indexes](AvroIndex.md) expose schema, codec, record counts and physical offsets. Physical and logical readers can select blocks, record ranges and ordered top-level fields across all four supported codecs. Skipped record prefixes and omitted fields are validated without constructing their record dictionaries. Indexing skips payloads and requires an unchanged file. SQL file scans and automatic table creation remain open.

### Ranked minimum and maximum

R14 [ranked extrema](RankedExtrema.md) add list-valued MIN and MAX for
groups and window frames. Selection retains the best candidates in stable
order, with a separate set of seen keys for DISTINCT. The count accepts
positive integer literals and bounded constant integer expressions.
Regression cases cover empty and all-null schemas, frame exclusions,
journal replay and checkpoint recovery. R14 remains open for the outstanding
query conformance work.

### Per-row window distances

R19 adds [streaming XLSX export](ExcelInterchange.md) with literal text, typed numeric and Boolean cells, cancellation and worksheet bounds. Tests exercise XML relationships, escape sequences, reused input buffers and malformed values. Multi-sheet export validates descriptors before writing. Discovery and ordered row scans share worksheet resolution, and a workbook scan reads shared strings once. Typed export writes date, clock, timestamp and duration serials with workbook styles. General style rendering, formula evaluation and SQL workbook scans remain open.

R14 now covers [row-dependent window frames](WindowExpressions.md#row-dependent-window-frames), including repeated ordering keys, fractional numeric distances and interval columns. SQL-62 through SQL-64 in the [executable inventory](SqlConformance.md) pair results with invalid queries. `WindowVariableDifferentialTests` compares sums and counts with an independent scan of 291 rows across three partitions. Reopen tests exercise a stored view. This leaves the broader SQL inventory and R18 window vectorization open.

R14 [list relations](ListRelations.md) support dependent list expansion and multidimensional subscripts. SQL-65 and SQL-66 cover table positions, aliases and rejected inputs. The tests also cover nested lateral joins, left-side preservation, deferred schema resolution and cancellation. Dimension expressions can vary by row. Tests cover rectangular and ragged shapes, ordinality, fixed arrays and scalar dimension metadata. Correlated tokenization and registered application table functions preserve unmatched left rows and repeated inputs.

### Timestamp parsing

R15 [extended timezone parsing](ExtendedZoneParsing.md) resolves numeric offsets and named zones before checking the finite microsecond range. Tests cover astronomical years, ISO and calendar weeks, skipped and repeated local times, mixed layouts, journal recovery and checkpoint reopen. New [checkpoint and journal payloads](ZoneMetadata.md) record the embedded IANA release after the commit identifiers. Recovery rejects a different release. Legacy files remain readable with unknown historical provenance. R15 stays open for the remaining numeric overload review.

### Managed geometry persistence (R15)

[Geometry columns](GeometryStorage.md) use the bundled spatial.geometry codec
at version 1. The type supports WKT assignment and structural comparison.
After loading spatial, SQL can interpolate a route position, extract a
section or locate the nearest point by fraction of planar line length.
These operations preserve Z and M on geometry results. Geographic distances
require a suitable projected coordinate system for these operations.
Spatial functions require activation. [Extension codecs](ExtensionCodecs.md) store
application types through explicit registration. A file with a missing or older
codec opens, keeps the stored bytes and fails only when such a value is read. Keys,
indexes, `VARIANT`, disk spill, in-memory databases and attached files do not
support application types.

### Numeric vector operations (R15)

[Vector metrics](VectorMetrics.md) accept extended numeric components and
preserve representable distances across extreme magnitudes. Tests cover
nearest-neighbour ordering, cancellation in products, type declarations and
recovery. Metrics convert each component to binary64, so differences below
that precision can still disappear before arithmetic.

### Bracket slicing (R15)

[Bracket slices](BracketSlices.md) support per-row endpoints, negative
strides and Unicode scalar indexing. Tests cover typed empty results,
prepared parameters, nested collections and recovery after checkpointing.
R15 still requires the remaining numeric and persistence checks in the
[type and function inventory](TypeFunctionConformanceInventory.md).

### Floating-point SQL operations (R15)

[IEEE arithmetic and metadata](IeeeFloatingPoint.md) covers signed-zero negation,
single-precision magnitudes and rounding, Boolean classification and adjacent
values. Tests check bit patterns, empty result schemas, catalog signatures and
persistence. R15 stays open for the remaining numeric overloads.

### Collection result types (R15)

[Collection declarations](CollectionDeclarations.md) carry typed list, array, map and lambda results through empty and all-null projections. The fixtures check CTAS schemas and stored values after journal replay and checkpoint recovery. Typed list sums and averages retain their widened result types for direct calls and literal aggregate names. Dynamic operation names declare `VARIANT`. R15 remains open.

### JSON projection types

R15 [JSON result schemas](JsonResultSchemas.md) cover grouped and window
documents, inspection functions, literal path shapes and typed transformations.
Literal schemas are compiled once during binding. Row-dependent schemas
declare `VARIANT`, and mixed path shapes declare `VARIANT` lists. The remaining type and collation
work is tracked in the [R15 inventory](TypeFunctionConformanceInventory.md).

### Join collations

R15 [join collation policies](JoinCollations.md) cover direct equality,
`USING` and `NATURAL` hash join keys, plus ASOF ordered and partition keys.
`SqlCollatedCompositeTests`, `SqlAsOfCollatedPartitionTests` and
`SqlAsOfTextOrderTests` exercise these policies. R15 remains open for the
remaining type, function and collation evidence in the inventory.

### Wide integer bit operations (R15)

[Wide integer bit operations](WideIntegerBits.md) cover unsigned 128-bit and arbitrary precision operators, shifts, grouped, list and window reductions, and packed position ranges. The WideBit tests check mixed signedness, oversized counts, decimal limits, empty result schemas and durable round trips. This closes the extended bit operations case in MATH-17. The broader R15 conformance review remains open.

### Function discovery (R14)

[Function discovery](FunctionDiscovery.md) covers native overloads, parameter names,
return types and variadic prefixes. Inventory tests check identifier uniqueness,
overload keys and parameter alignment. Each family has representative SQL tests.
R14 remains open for unregistered functions, dynamic signatures and full catalog conformance.

### SQL binding

The [native catalog](NativeCatalog.md) adds metadata for schemas, constraints, dependencies, indexes, views, sequences, types, functions, keywords, databases, versions and handle-local state. The settings surface reports the session settings, including `schema`, `search_path`, `TimeZone`, resource limits and the [arithmetic modes](SessionSettings.md#division-and-remainder). [SQL checkpoint calls](sql-checkpoints.md) publish committed state and keep older snapshots readable. Complete built-in overload discovery, operational settings and storage statistics remain open under R14 and R15.

Connection-scoped [catalog discovery](Attachments.md#discover-attached-catalogs)
includes attached databases in expanded listings and supports scoped table and
schema listings and qualified relation descriptions. `DatabaseConnection` can
select an attached catalog and schema with `USE alias` or `USE alias.schema`;
unqualified queries and supported single-catalog writes use that selection.
The [single-database write limit](Attachments.md) is accepted under D4. Complete metadata coverage remains open.

R14 now includes [macro defaults and overloads](SqlMacroArguments.md) and
[search path membership](SearchPathFunction.md). [Typed and temporary macros](SqlMacroArguments.md) support scalar and table calls,
snapshot rollback, temporary shadowing and lexical names in lambdas and list
comprehensions. [Schema-qualified macros](SqlMacroArguments.md#schemas-and-search-path) support
explicit calls, search-path lookup, schema removal and recovery. General
lexical scoping across nested queries remains open.

[Extended literals and calendar series](SqlExtendedLiterals.md) now include
newline-separated quoted literals across comments and escape expansion. Adjacent
quoted literals on the same line and dollar strings adjacent to another literal require an explicit
concatenation operator. Lateral `generate_series(t.a,t.b,t.s)` and
`range(t.a,t.b,t.s)` can infer calendar arithmetic from three outer inputs without
temporal keywords in the call. R14 remains open for the wider SQL inventory.

### BIGNUM precision budgets (R15)

[Per-handle digit limits](BigNumberLimits.md) bound text parsing and checked BIGNUM results. The BigLimit tests cover concurrent handles, query capture, rollback, prepared statements and reopening files. Broader numeric function coverage remains open.

### Pattern filters and null-safe comparisons

R18 [ordinal text filters](SqlVectorizedScans.md#ordinal-text-functions-in-filters) support prefix, suffix and substring searches on literal or column operands. Batch comparisons cover character counts, UTF-8 lengths and substring positions in WHERE and aggregate FILTER. Dynamic bounds and nested scalar calls still use the row engine.

R18 adds [batch pattern and identity filters](SqlVectorizedScans.md#pattern-and-null-safe-filters). Differential tests compare row execution with scalar and vector batches across nulls, quoted literals, Unicode, compound negation, aggregate filters, ordered pages and reopened files. `SqlPatternBenchmarks` and `SqlIdentityBenchmarks` measure the two execution paths. Dynamic patterns and compound regular expression predicates retain row execution. Joins, external sorting, windows and recursion remain open.

### Recursive text comparisons (R14 and R15)

[Recursive collation rules](RecursiveCollations.md) apply to working rows, keyed history, duplicate detection and downstream projections. The [type inventory](TypeFunctionConformanceInventory.md) also records evidence for existing set operations, joins over derived relations and dynamic views. Recursive type conversion and resource limits still require separate verification.

### Computed numeric predicates (R18)

Direct scans can use [typed arithmetic predicates](SqlVectorizedScans.md#computed-numeric-predicates) in `WHERE` and aggregate `FILTER`. Comparisons, membership, ranges and null checks share the 64-step calculation budget with other expressions. If materializing a predicate overflows, the engine replays the original predicate over the selected rows in order to preserve short-circuit behavior. Exact decimal arithmetic, unsupported functions and expressions over budget retain row execution. R18 remains open for broader operator coverage.

### Computed aggregate inputs (R18)

[Batch arithmetic](SqlVectorizedScans.md) now feeds grouping keys, numeric reductions and distinct counts. Repeated expressions share bounded instructions. Each aggregate filter retains its own selection. Parity fixtures cover mixed integer and DOUBLE consumers, overflow, cancellation, batch boundaries and durable reads. Unsupported operands and computed WHERE predicates continue to run through the row engine. Joins, external sorting, windows and recursion remain open.

### Ordered calculations

R18 supports [checked integer projections](SqlVectorizedScans.md#computed-numeric-projections) and retains integer precision through nested arithmetic until a floating-point operation requires conversion. It can order typed batches by supported integer and DOUBLE expressions or their output aliases, including hidden and secondary keys, and project arithmetic over the retained page. Full sorts, top-N pages and WITH TIES are supported. Projection and ordering calculations share a 64-step budget, and retained computed values use pooled storage. [Ordered scans](SqlVectorizedScans.md) describe the supported expressions and key types. [Hidden-key tests](../tests/ReactiveDB.Tests/SqlComputedHiddenOrderTests.cs) compare results with the row engine. Full ordering still retains all matching rows in memory.

Eligible scans also lower typed literal `IN` and `NOT IN`, `NOT BETWEEN` and
nested `NOT` with SQL null semantics. Supported membership inputs are direct
INTEGER, BIGINT, DOUBLE and binary text columns; unsupported expressions,
collations and subqueries retain row execution. [Vectorized scans](SqlVectorizedScans.md#membership-and-negation-filters)
describe the supported literal forms and comparison rules.

### Point reads

R18 now reuses validated integer primary-key bindings for repeated SQL text on the same table layout. The cache uses weak references to SQL and layout identities. Each query captures its own immutable row index. [Point-cache tests](../tests/ReactiveDB.Tests/SqlPointCacheTests.cs) cover concurrent readers, schema changes and snapshot isolation. Performance evidence is limited to the measured workloads and does not close the vectorized operator matrix.

### Local CSV input (R19)

[Rooted file scans](SqlFileQueries.md) support custom quotes, null markers,
logical preambles, explicit sampling limits and full-file inference.
Callers can observe skipped width and conversion failures per file without
receiving field contents. Malformed quoting remains fatal. With
`store_rejects=true`, rejects can be queried through `reactivedb_rejects()`.
Remote file access remains open.

### Interoperability boundary

- [SQLite access](SqliteAccess.md) adds signed rowid seeks, inclusive ranges and physical secondary index scans. Live connections expose ordered index, index-column and foreign-key metadata. [Index seeks](SqliteIndexSeeks.md) support prefixes and ranges on explicit column indexes.
- [SQLite constraint seeks](SqliteIndexSeeks.md) have provider-generated fixtures for multi-page descending ranges, foreign-key actions before unique constraints, non-ASCII identifiers and integer storage keys in `WITHOUT ROWID` tables. Snapshot lookups distinguish names such as `tÄ` and `tä` in tables, generated expressions and explicit indexes. The smoke app verifies both prefix and descending range seeks against a 240-row composite constraint.
- [Registered snapshot functions](SqliteIndexSeeks.md#registering-a-deterministic-scalar-function) support generated values, computed-key verification and materialized import. Destination function and expression definitions remain outside the migration contract.
- [Snapshot collation registration](SqliteIndexSeeks.md#registering-a-text-collation) binds application comparisons to physical and named lookups. Migration of custom orders remains open.
- [Computed SQLite keys](SqliteIndexSeeks.md#looking-up-computed-keys) support physical and named snapshot seeks over bounded expressions, including grouped arithmetic, numeric and null constants. Grouped columns preserve collation and locator identity. Expression-index migration remains open.
- [Named secondary seeks](SqliteIndexSeeks.md#fetching-complete-rows-through-a-secondary-index) resolve signed rowids and composite primary locators, project logical fields and reject dangling targets. Tests cover partial indexes, overlapping key fields with different collations, and overflow payloads.
- [WITHOUT ROWID primary seeks](SqliteIndexSeeks.md#seeking-a-without-rowid-table) stream physical records or named logical rows by primary prefix or inclusive range. Named reads reuse the same schema for bounds and projection. Tests cover composite storage order, shared constraint directions, multi-page traversal and skipping an unrelated damaged subtree.
- [SQLite snapshots](SqliteSnapshots.md) support offline, read-only schema and
  table access for rowid and [`WITHOUT ROWID` tables](SQLiteWithoutRowId.md). Named reads restore integer primary key aliases, primary-key storage order and supported missing trailing defaults. Snapshot SQL binds a single table through `sqlite_scan('input', 'table')`. Stored generated values and a bounded subset of [virtual expressions](SqliteSnapshots.md#generated-columns) are available in named reads, queries and migrations. General SQLite expression evaluation remains open. [Typed migration](SqliteMigration.md) imports physical records, named columns or projected query results from one table at a time into an explicitly defined destination. For a consistent offline copy, [WAL snapshots](SqliteSnapshots.md#immutable-wal-snapshots) include committed changes through the last valid transaction. [Automatic SQL table migration](SqliteCatalogMigration.md) profiles storage classes, preserves primary keys and publishes selected tables together. It imports supported simple secondary indexes, compatible inert defaults, binary UNIQUE constraints, [portable CHECK predicates](SqliteCatalogMigration.md#check-constraints) (cross-column numeric comparisons, exact fractional thresholds, ranges, membership and null tests) and immediate foreign keys between selected tables. The importer validates retained constraints before publication and omits unsupported definitions. Writing back, virtual tables and full translation of defaults, secondary indexes, triggers and foreign keys remain open. Live access uses the separate SQLite adapter.
- [SQL file transfers](sql-copy.md) cover CSV, JSON, JSON Lines and Parquet
  under a host-configured local root. `COPY FROM` accepts ordered file lists
  and leaf globs in one atomic insert. `COPY TO` supports staged Hive-partitioned
  output and append-only directory batches. Partitioned overwrite replaces the
  entire destination directory. SQL `COPY` has a narrower type range than
  the managed Parquet APIs. [Arrow IPC](ArrowManagedBatch.md) uses managed
  stream and file APIs. [Leased exports](arrow-managed-export.md) bound each
  standalone IPC stream by encoded bytes and row count, waiting for the final
  consumer to release it before renting another. [Atomic Arrow imports](arrow-atomic-import.md)
  enforce limits on input bytes, record rows and decoded cells before publishing
  one table version. These limits do not cap memory allocated by a projector.
  IPC stream and file reads include `LargeBinary`, `LargeUtf8` and
  `FixedSizeBinary`. Managed batch re-export, including leased streams, preserves
  those layouts. Ordinary schema-based writes retain their existing mappings.
  `ArrowWideOffsetTests`, `ArrowFixedBinaryTests` and `ArrowWideExportTests`
  cover the read and re-export paths.
  [Byte views](ArrowByteViews.md) map `BinaryView` to `byte[]` and `Utf8View`
  to `string`, including nested and dictionary values, managed slices and flat
  leased exports. Values up to 12 bytes are inline. Writers use one external
  payload buffer and readers accept multiple. The reader limits logical byte-view data
  to 256 MiB across each record batch.
  [Dictionary writing](ArrowDictionaryWriting.md) is opt-in through
  `WriteDictionaryStreamAsync` and `WriteDictionaryFileAsync`. The row overloads
  take `rows, schema, encoding, destination, token`, with `decimalTypes` before
  `encoding` for decimal schemas. Managed batch overloads take
  `batch, encoding, destination, token`. `ArrowDictionaryEncoding` selects
  columns, bounds each dictionary and optionally enables LZ4 or Zstandard.
  Writers use signed 8, 16 or 32-bit indices, null indices and delta additions.
  [Zstandard and LZ4 IPC](ArrowCompression.md) are detected automatically on
  stream and file reads, including dictionary batches. `WriteZstdStreamAsync`,
  `WriteZstdFileAsync`, `WriteLz4StreamAsync` and `WriteLz4FileAsync` accept
  rows, decimal schemas and managed batches. LZ4 reads accept linked and
  independent frames with optional checksums and content size. External
  dictionary IDs are unsupported. LZ4 writers use independent 4 MiB blocks,
  a content checksum and a raw buffer with a `-1` prefix when compression is
  not beneficial. `ArrowReadLimits` accepts an optional fourth
  `maxDecodedBytes` argument and the same decoded limits apply to both codecs.
  R19 remains open.
  Application-provided streams also support bounded UTF-8 text and binary reads.
- R19 [sensor flag expressions](SqliteIndexSeeks.md#reading-sensor-flags) require verification against provider-generated values and computed index seeks, including negative and oversized shift counts and [grouped literal defaults](SqliteCatalogMigration.md) on records predating ALTER TABLE. Verify that later inserts distinguish omitted fields from explicit nulls and that a migrated CHECK with hexadecimal or scientific-notation bounds rejects out-of-range updates atomically. Verify that CHECK(flag) accepts null while CHECK(flag IS TRUE) rejects it.
- [SQLite catalog migration](SqliteCatalogMigration.md) previews explicit index definitions without profiling rows, so the preview cannot establish the final target type of an equality guard. Grouped binary column indexes and partial indexes with non-null tests on key columns can be rebuilt. A single `IS NULL` or `IS NOT NULL` test on a non-key column is retained as a partial index. A single equality with a signed decimal integer constant is retained when its SQLite column has INTEGER affinity and profiles to `BIGINT`. `Supported` skips an incompatible guard; `RequireAll` fails before publication. Native index definitions also accept a single column null test or equality on an `INTEGER` or `BIGINT` column with a signed decimal constant in range, with query plans restricted to recognized predicates that imply membership. SQLite case and single-argument trim keys over TEXT imported as VARCHAR retain ASCII case and space rules. General predicates and other computed index migrations remain open under R19.
- [Optional live adapters](LiveDatabases.md) from [PR #618](https://github.com/ChrisPulman/ReactiveDB/pull/618) use application-supplied ADO.NET
  providers for SQLite, PostgreSQL, MySQL and SQL Server. SQLite supports
  prepared transaction batches, typed projections with selected columns,
  and [ordinal imports](SqliteMigration.md) into memory or durable files.
  All four adapters support typed query streams and atomic prepared batches.
  [Returning batches](ReturningBatches.md) correlate each provider result with
  its input command before commit and reject unexpected extra result sets.
  [Scalar commands](RelationalScalars.md) distinguish no row from SQL NULL
  and deliver one provisional result per prepared batch input.
  Applications can request transaction isolation and scope work to nested
  savepoints when the supplied provider supports them. The recording-provider
  suite checks rollback after a failed restore, callback lifetime and cleanup.
  Validate provider
  versions, server behavior, Native AOT deployment, transport and client
  isolation before release. SQL attachment and federation remain open.

## Release acceptance evidence

R19 [SQL full-text search](SqlFullText.md) covers create, replace and drop, scoped BM25 scoring, transactional updates and versioned analyzer recovery. Optional English Porter stemming and custom stopword sets apply to both documents and queries. [Incremental updates](FullTextUpdates.md) maintain postings for changed documents during writes and journal replay. Full checkpoints and replacement definitions rebuild the index on recovery.

Keep R25 open until every earlier requirement has evidence for the intended deployment scope. The [R01–R08 audit](readiness-audit/R01-R08.md), [R09–R16 audit](readiness-audit/R09-R16.md) and [R17–R24 audit](readiness-audit/R17-R24.md) distinguish historical results from checks that must run again on the integrated candidate. The [IoT deployment requirements](readiness-audit/IoT.md) cover the additional interoperability, concurrency and transport scenarios.

## Issue and milestone tracking

The [milestone dashboard](https://github.com/ChrisPulman/ReactiveDB/milestones) counts one issue per readiness requirement, including the eight requirements verified before tracking began. Each requirement counts equally, regardless of implementation effort. Track smaller steps in the issue checklist and link the supporting test or review evidence there.

Use `Refs #number` in a contributing PR. Use `Closes #number` only in the PR that records final verification and removes the completed requirement from this file. Assign the issue to its milestone and leave the PR milestone empty to avoid counting the same work twice.

- [M1 – Durability & Recovery](https://github.com/ChrisPulman/ReactiveDB/milestone/1)
- [M2 – API & Platform Stability](https://github.com/ChrisPulman/ReactiveDB/milestone/2)
- [M3 – SQL Feature Parity](https://github.com/ChrisPulman/ReactiveDB/milestone/3)
- [M4 – Database Engine](https://github.com/ChrisPulman/ReactiveDB/milestone/4)
- [M5 – Data Interoperability](https://github.com/ChrisPulman/ReactiveDB/milestone/5)
- [M6 – Performance & Security](https://github.com/ChrisPulman/ReactiveDB/milestone/6)
- [M7 – Production Release](https://github.com/ChrisPulman/ReactiveDB/milestone/7)

## Recorded API evidence

R19 [Avro interchange](AvroInterchange.md) resolves named record, enum and fixed references during streaming import and export. Opt-in logical readers and writers preserve dates, times, local and UTC timestamps through nanoseconds, UUIDs, durations, exact decimals and per-value scales. Existing APIs still expose the physical representation. [General unions](AvroInterchange.md#union-values) carry a branch index with their payload. Nullable pairs retain their unwrapped values. `ReadResolvedAsync` projects physical records into reader field order with aliases, promotions, defaults and union remapping. `ReadResolvedLogicalAsync` applies reader annotations to resolved values and defaults. Both resolution paths check precision and scale when matching two decimal schemas. Tests cover independent wire data, namespace isolation, recursive values up to 64 levels and named fields in Iceberg manifests. Compressed manifest tests use both matching and mixed Snappy and Zstandard codecs. Readers verify Snappy checksums and cap Zstandard windows and decoded blocks at 64 MiB.

R19 now includes named CSV reader options, configurable COPY null markers, redacted conversion errors, signed decimal round trips, full JSON schema discovery and bounded compressed stream reads. [CSV recovery](CsvRecovery.md) allows SQL `read_csv` and `read_csv_auto` with `ignore_errors=true` to skip row-width and conversion failures. `null_padding` fills missing trailing fields. `rejects_limit` caps redacted callback diagnostics only. Malformed quoting remains fatal. `store_rejects=true` keeps bounded, queryable reject records for the session. The [interchange inventory](InterchangeInventory.md) tracks the remaining R19 gaps.

**R13 ([#330](https://github.com/ChrisPulman/ReactiveDB/issues/330)).** The
[public API review](api-review.md) records contracts for 71 named exported types
and 379 public member entries on each target. The
[package compatibility gate](api-compatibility.md) compares both target
assemblies with the latest published release and rejects per-framework API
removals. The released baseline for this review was `0.0.1-alpha.3`.

**R15 ([#332](https://github.com/ChrisPulman/ReactiveDB/issues/332)).** The
[packed BIT API](bit-sequence-functions.md) preserves logical lengths in
SQL casts, sort keys, nested lists, journal replay and checkpoints.
The `R15-BITWISE` inventory case checks width preservation, nulls and
aggregate results. Focused tests also cover grouped, list and windowed
reductions, including sliding frames and rollback after a width mismatch.
Applications
expecting text from bit constructors and aggregates must explicitly cast to
`VARCHAR` or call `ToString()`. The R13 counts above predate this addition.

[Extended numeric math](ExtendedNumericMath.md) covers wide integer functions, mixed floating-point quotients and output declarations on empty and all-null inputs. Division of two exact integers involving BIGNUM or UHUGEINT rounds the ratio once, including subnormal results. Recovery fixtures cover both scalar calculations and nested values. R15 remains open for the wider release evidence in the [type inventory](TypeFunctionConformanceInventory.md).

[VARIANT columns](Variant.md) now retain mixed scalar types, objects, arrays
and embedded nulls through journal replay and checkpoints. Tests exercise
direct extraction, path lists, recursive containment and corrupt payloads.
Normalization preserves frozen values. Binary comparison keys follow the
same ordering as nested values. Grouped arrays and objects preserve nulls,
and window frames can collect arrays. The inventory covers explicit JSON
conversion, exact temporal payloads and grouped aggregates. R15 remains
open for broader conversions, extension types and external columnar formats.

At the time of the R13 review, the [packaged example gate](api-compatibility.md#compile-documented-c-examples)
compiled all 33 C# blocks as 22 programs on each target. Local Windows x64
verification passed the warnings-as-errors solution build, the packaged
Native AOT consumer runs, and 5,960 TUnit tests with exact 100% library line
and branch coverage on both .NET 10 and .NET 11.

The R14 [conformance inventory](SqlConformance.md) now records prepared common table expressions, decimal and composite declarations, quoted projection aliases and scalar subquery assignments. R14 and R15 remain open for the outstanding grammar, type and function cases.

R19 [application scalar extensions](application-scalar-extensions.md) accept typed callbacks with zero through three arguments and span callbacks with declared signatures. Tests exercise null handling, ordering, cancellation and concurrent queries. Vector callbacks, aggregate and table functions remain open.

### Parquet row-group filtering (R19)

[Stream scans](ParquetPruning.md) support explicit pruning controls and
per-group diagnostics. Signed integer statistics use column metadata field
12. Compound comparisons, ranges and membership retain SQL residual filtering.
Optional split-block Bloom filters cover non-Boolean physical leaves. Stream
queries probe selected blocks for signed integer equality and membership when
statistics alone cannot exclude a group. Local SQL scans of one Parquet relation
can apply the same filters to paths, lists and globs with matching physical
schemas. R19 remains open for additional predicate types, mixed-schema
pushdown and more complex query shapes.

### Live multiple-result commands (R19)

[Multiple-result streaming](LiveDatabases.md#stream-multiple-result-sets) returns indexed dictionary or projected rows from one command. Empty sets preserve subsequent result indexes. Provider fixtures cover cancellation during result transitions, early disposal, transaction rollback and savepoint reuse. Live server and provider compatibility checks remain open.

### Live table scans (R19)

[Structured scans](LiveDatabases.md#scan-a-live-table) push projection, comparisons, ordering and row windows to SQLite, PostgreSQL, MySQL and SQL Server. Exclusive keyset bounds support up to 32 mixed-direction columns, nullable keys and simultaneous lower and upper bounds. The adapter tests check quoting, parameter binding, typed projection, cancellation and reader disposal. Verification against each supported server version remains open.

### Live catalog discovery (R19)

[Live metadata](LiveMetadata.md) covers schemas, views, triggers, index parts and foreign keys across the four live adapters. SQLite can also report table storage options and foreign-key violations. Provider fixtures verify command text and parameter binding. Server-version and permission matrices remain open.

### SQLite index seeks (R19)

[Snapshot index seeks](SqliteIndexSeeks.md) support leading keys and inclusive ranges on explicit column indexes. Tests cover interior records, skipped branches, overflow payloads, cancellation and mixed storage classes. Automatic indexes, expression terms and custom collations remain outside this seek API. R19 remains open.

### SQLite source diagnostics (R19)

[Live diagnostics](SqliteDiagnostics.md) expose integrity checks, storage
counters and scan plans for migration planning. They use the SQLite provider
supplied by the application. They do not verify a migration or protect
against concurrent changes between separate checks.

### Application table functions (R19)

[Application table extensions](application-table-extensions.md) expose fixed-schema asynchronous readers through SQL after a bundle is loaded. Readers receive typed literal arguments and optional projection, comparison and limit hints. SQL rechecks the full predicate. The EXT-06 fixture compares pushdown settings and covers cancellation during a pending read. Dynamic binding, partition-local scan state and planner use of row estimates remain open under 19.4.3.

Application aggregates are available with the limits listed under EXT-05. A failed registration leaves no functions behind (EXT-03). Two minimal applications are published and run with Native AOT on both targets (EXT-14).

### Nested JSON transfers (R19)

[JSON COPY](NestedJsonCopy.md) reads and writes lists, fixed arrays, tuples,
structs, tagged unions and maps with scalar keys in JSON Lines and array files.
The destination schema determines how nested values are decoded. Tests cover
wide numeric values, field ordering, duplicate keys, multi-file rollback,
database export and recovery. JSON record limits still apply. Configurable
depth limits and the broader interchange inventory remain open.

### Whole-file and JSON value queries (R19)

[Local file readers](SqlFileQueries.md#complete-files-and-json-values) now expose
`read_text`, `read_blob`, `read_json_objects` and `read_ndjson_objects` through
the existing directory grant. Whole-file reads check a host-configured byte limit
before allocation. Tests cover duplicate inputs, missing globs, invalid UTF-8,
cancelled reads and persistence of copied content across journal and checkpoint
recovery. Remote file providers remain open.

### Local SQL file queries (R19)

[File queries](SqlFileQueries.md) expose local CSV, JSON, NDJSON and Parquet sources through an explicit directory grant. Queries support joins, ordered path lists, glob expansion, by-name unions and Hive partition columns. Schema discovery samples CSV and JSON inputs. File contents remain external to transaction snapshots. Partition columns can have declared types, and files that the `WHERE` clause excludes by partition value are not opened. Parquet metadata functions describe local files from their footers without decoding data pages. IO-10 remains open for broader scan options and optimizations.

### Delta Lake transaction history (R19)

[History streams](DeltaLakeHistory.md) read an inclusive range of retained JSON commits without
opening Parquet data. Tests cover detached metadata, individual actions, bounded lines, fragmented
reads, cancellation and early disposal. Checkpoint recovery and row-level change data remain open.

### Delta Lake partition reads (R19)

The [Delta Lake reader](DeltaLakePartitions.md) restores typed columns from active log entries and filters files before opening Parquet data. Coverage includes replay across versions, malformed values, nulls and name collisions. Partition reads include isolated binary values, exact decimals through 38 digits and feature-gated unzoned timestamps. Checkpoint recovery, deletion vectors, column mapping and other reader features remain open.

### Storage inspection

R14 [storage inspection](StorageInspection.md) adds queryable database size, checkpoint and journal metadata and logical column ranges. The memory measurement estimates row slots. Allocator peaks, spill accounting and query-owned temporary file inspection remain open under specification §20.5.

## Complete engine scope blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R14 | Build and close the SQL conformance inventory ([#331](https://github.com/ChrisPulman/ReactiveDB/issues/331)) | Inventory statements, expressions, transactions, catalog behavior, joins, aggregates, windows and recursion. Implement missing grammar identified by the inventory. Each inventory entry has executable semantic and error tests. |
| R15 | Complete types and scalar and aggregate functions ([#332](https://github.com/ChrisPulman/ReactiveDB/issues/332)) | Inventory type conversion, precision, overflow, null semantics, collations, temporal behavior and nested types. Implement missing functions and check type inference for nested results in empty or all-null queries. Verify edge cases and persisted round trips. |
| R18 | Complete vectorized execution ([#335](https://github.com/ChrisPulman/ReactiveDB/issues/335)) | Implement the execution operators needed for the full query scope. Demonstrate result equivalence, cancellation and allocation behavior for scalar and vectorized paths. |
| R19 | Complete interchange and extension capabilities ([#336](https://github.com/ChrisPulman/ReactiveDB/issues/336)) | Inventory required import, export and extension features, including Parquet. Implement pure C# Native AOT-compatible paths and test schema fidelity, invalid input, round trips and platform support. |

### ORC row and column interchange (R19)

The optional [ORC reader](OrcInterchange.md) decodes uncompressed, zlib, Snappy, LZO, LZ4 and Zstandard stripes. Coverage includes RLEv1 and all four RLEv2 modes, direct and dictionary strings, nullable nested values, exact decimal and timestamp components, stream boundaries and cancellation. `OrcReaderBenchmarks` measures scans of 13,000 integer rows. The installed-package smoke test reads an independent one-row fixture. The [Apache example check](OrcInterchange.md#independent-files) verifies four compressed files, including row-by-row comparison of equivalent LZ4 and Zstandard data. Root projection and row windows now skip unselected stream ranges and whole stripes. `OrcProjectionIoTests` verifies physical reads, and the independent file checks compare pages with full scans. Async metadata inspection skips stripe payloads. Column batches share projection and window logic with the row reader, with one slice per nonempty stripe intersection. `OrcBatchIoTests` verifies physical range selection and `OrcBatchBenchmarks` compares dictionary and column scans of 8,192 integers. `OrcReadOptions.FieldPaths` now prunes unrequested struct children in rows and batches, including list elements and map values. Byte-range tests confirm the reader skips sibling streams and preserves required ancestors and keys. R19 remains open for SQL integration, broader writer coverage and cross-writer validation.

### Iceberg snapshot selection (R19)

The [Iceberg adapter](IcebergHistory.md) now selects a branch, a tag or the recorded main snapshot at an instant. It follows rollbacks and resolves timestamp ties in log order. The manifest reader checks the entire list for delete manifests before exposing data. Snapshots can mix Parquet, Avro and ORC files. Readers dispatch by manifest format and preserve the CLR values of each adapter. Applying row deletes, normalizing fields across schema versions and supporting metadata version 3 remain open.

### ORC export (R19)

The optional [ORC writer](OrcExport.md) streams nullable scalars, lists, maps, structs and tagged unions to non-seekable destinations using DIRECT stripes with optional zlib, Snappy, LZO, LZ4 or Zstandard blocks. The writer bounds encoded bytes and cell counts independently. Apache ORC Java 2.3.1 read the historical-date fixture and a two-stripe list, struct, map and union fixture in all six output modes. The reverse test reads an Apache-generated zlib file with nullable lists. Nested round trips exercise empty and null containers and nullable union payloads across stripes. Index generation and broader cross-reader validation remain open. R19 stays open pending broader interchange verification.

### Arrow decimal, interval and Null interchange

R19 includes [exact decimal, interval and Null fields](ArrowScalars.md) for IPC
files and streams. Decimal coefficients retain their signed scale and declared
width. Calendar intervals keep months separate from days and elapsed time.
Null fields carry a row count without allocating a data buffer. Applications
must choose a projection that fits their storage schema before importing them.

### Nested Arrow IPC (R19)

[Nested Arrow IPC](ArrowNested.md) reads and writes List, LargeList, FixedSizeList, ListView, LargeListView and Struct values in streams and files. Lists and list views use `object?[]` and structs use `Dictionary<string, object?>`. List-view input ranges may overlap. Limits charge both physical children and visible slots. [Arrow maps](ArrowMaps.md) use `ArrowNestedType.Map(key, value)` and `KeyValuePair<object, object?>[]`, preserving entry order and duplicate keys. Keys are non-null and values may be null. Explicit nested schemas have a maximum depth of 32 and 65,536 nodes. Nested dictionary encoding remains open, as does the broader interchange inventory.

[Arrow run-end encoding](ArrowRuns.md) uses `ArrowNestedType.RunEndEncoded(value, runEndBitWidth)` with signed 16-, 32- or 64-bit run ends. Consecutive equal values, including nulls, are coalesced into runs.

### Arrow temporal interchange

R19 includes [temporal IPC fields](ArrowTemporal.md) in Arrow streams and files.
The reader checks units, date boundaries and tick precision. The writer rejects
lossy microsecond conversions. File readers compare the opening schema, when
present, with the footer before returning rows. The remaining columnar types
and cross-platform evidence are tracked in [the inventory](ColumnarFormatInventory.md).

### Completed engine evidence

**R17 ([#334](https://github.com/ChrisPulman/ReactiveDB/issues/334)).**
[Query optimization](query-optimization.md) describes `ANALYZE` statistics,
residual-aware index selection and the extended [`EXPLAIN`](explain.md) fields.
`ANALYZE` collects exact row, null, distinct and index key counts from one
snapshot and publishes them with a monotonic version. Cancellation or failure
keeps the previous version. Statistics change estimates only, and the planner
chooses the access path with the fewest exact candidates. Executable
OPTIMIZER-01 through 06, 09, 10 and 12 tests and a seeded OPTIMIZER-14
corpus compare indexed and statistics-informed plans with an unindexed reference
across uniform, skewed, mostly-null, boundary, empty and single-row data.
Spilling, parallel and vectorized criteria (OPTIMIZER-07, 08, 11 and 13) remain
with R18. Known limits are listed in the optimization guide.

## Performance, security and release blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R25 | Complete release acceptance ([#342](https://github.com/ChrisPulman/ReactiveDB/issues/342)) | Review all remaining tasks and recorded evidence against the requested scope. Resolve release-blocking defects, verify a clean checkout and package, and publish accurate support, compatibility and known-limit documentation before declaring production readiness. |

### Paired sensor thresholds

R18 [column comparisons](SqlVectorizedScans.md#comparisons-between-columns) now evaluate a reading against thresholds stored in the same row. Batch filters support nullable numeric and binary text pairs, inclusive range bounds and null-safe equality. Dense integer pairs can use SIMD. Unsupported expressions retain row execution. R18 remains open for the other execution paths.

### Computed SQL projections

R18 evaluates [checked integer and DOUBLE arithmetic](SqlVectorizedScans.md#computed-numeric-projections)
in projections and ordering keys. The batch engine accepts `//`, `%`, `DIVIDE` and
`MOD`, checks promotion at each operator and preserves matching integer types.
Tests cover zero divisors, signed limits, nulls, nested arithmetic, pagination,
peer groups, cancelled enumeration and concurrent replay. Unsupported numeric
types retain row execution. Joins, windows, recursive operators and external
sorting still need batch execution and verification.

R18 also lowers direct DOUBLE grouping keys and distinct counts, including
mixed nullable keys and filtered batches. [Grouping tests](../tests/ReactiveDB.Tests/SqlVectorizedDoubleTieTests.cs)
check the first representative and distinguish decimal group equality from
the exact distinct count. Cancellation, snapshot reuse and warmed span
lookups have dedicated tests. These cases do not close the operator matrix.

### Asynchronous integer joins (R18)

[Integer batch joins](vector-hash-join.md#joining-asynchronous-integer-batches)
stream inner, left, right, full, semi and anti results in owned batches.
Input selections and null masks apply across batch boundaries. The right
side must fit in memory. SQL inner, left, right and full equality joins
use the same compact duplicate chains for integer keys and switch to
the SQL comparer for mixed keys. SQL still consumes individual probe
rows. Columnar SQL input and disk spill remain open.

### Bounded integer windows (R18)

[Integer windows](IntegerWindows.md) compute row and valid counts, sums,
averages and extrema over logical selections. Async windows carry state
across batches and wait only for the requested following rows. This API
does not change SQL planning. Automatic selection of this path for SQL
window queries and broader operator coverage remain open.

### Boolean batches (R18)

Direct [Boolean columns](SqlVectorizedScans.md#boolean-columns) now support
batch projections, nullable truth tests, comparisons, membership, ranges,
grouping, ordering and reductions. [Differential tests](../tests/ReactiveDB.Tests/BooleanReductionTests.cs)
compare row, scalar batch and vector execution across batch boundaries and
empty inputs. Mixed Boolean and numeric comparisons and unsupported arithmetic
retain the row path. R18 remains open for the remaining operator matrix.

### Integer set operations (R18)

[Integer batch sets](IntegerBatchSets.md) support distinct and duplicate-preserving
union, intersection and difference with selection and validity masks. The
[ordered comparisons](../tests/ReactiveDB.Tests/IntegerSetDifferentialTests.cs)
use independent row operations. [Composite tests](../tests/ReactiveDB.Tests/IntegerSetWideDifferentialTests.cs)
compare whole nullable rows across batch boundaries. Two-column batches use
inline pair keys. Wider batches probe stored keys with reusable spans.
SQL can use integer keys when all aligned columns are INTEGER with unique
labels. It switches to the general comparer on a runtime type change. SQL
still streams rows and uses concatenation for UNION ALL. End-to-end columnar
SQL execution, mixed-type batches and spilling remain open.

### Batch duplicate elimination (R18)

[Duplicate elimination](IntegerBatchSets.md) streams the first complete row
for each key. A key can cover all columns or an ordered subset. The
[differential suite](../tests/ReactiveDB.Tests/IntegerSetDistinctDifferentialTests.cs)
compares output against row operations for repeated keys, nulls and batch splits.
SQL DISTINCT and DISTINCT ON can index one or two nullable INTEGER expressions
without retaining a boxed array per entry. Other runtime types switch to
general tuple comparison without changing previously assigned positions.
[SQL integration tests](../tests/ReactiveDB.Tests/SqlIntegerDistinctIntegrationTests.cs)
cover ordered winners and paging. Unordered direct scans now discard repeated
integer, DOUBLE, Boolean and ordinal text keys after filtering and before paging and projection.
Supported numeric arithmetic can supply keys and payloads. The
[computed scan tests](../tests/ReactiveDB.Tests/SqlIntegerComputedDistinctTests.cs)
compare nullable results and overflow timing with the row engine.
Ordered queries and explicit collations retain row-based winner selection.
[Finite ordered pages](IntegerBatchSets.md#ordered-winner-pages) can retain at most
the offset plus limit in winners, including when an evicted key returns.
Unordered membership and unbounded ordered queries grow with distinct key count.
There is no disk spill path.
[Percentage paging tests](../tests/ReactiveDB.Tests/SqlIntegerPercentTests.cs)
cover exact decimal limits, offsets and cardinality after duplicate elimination.
Targeted SQL tests verify plan selection, ordered results, scalar fallback,
cancellation and paging against the engine on .NET 10 and .NET 11.
The [package smoke checks](../samples/Smoke/DistinctScanChecks.cs) cover
mixed-key projection in a Native AOT consumer. See the
[SQL benchmark](IntegerBatchSets.md#end-to-end-sql-benchmark) for measured
time and allocation costs. Cross-platform CI and broader coverage remain open.

### Filtered aggregate batches

Eligible global and grouped batch plans support aggregate-local `FILTER` for
`COUNT(*)`, supported typed reductions and `COUNT(DISTINCT column)`. Group
membership is determined before each aggregate's filter, so a group remains
visible even when no rows match that filter. Unsupported aggregate arguments,
reducers, predicates or collations continue on the row engine. See the
[vectorized operator inventory](vectorized-execution.md) for the supported shapes.

### Completed performance evidence

**R20 ([#337](https://github.com/ChrisPulman/ReactiveDB/issues/337)).** The
[CI performance gate](end-to-end-benchmarks.md#ci-performance-gate) measures
ten end-to-end read, write, join, aggregation and recovery workloads at two
sizes, plus two scalar SQL microbenchmarks, on hosted Linux, Windows and macOS.
The PR base revision and the candidate run in four balanced alternating rounds on the same
runner. The agreed limits fail a case when its median time per operation is
more than 15% above the base revision, or its median allocated bytes are more
than 10% above that revision. Raw samples, host details and the comparison are kept as CI
artifacts.
