# Production readiness

ReactiveDB remains under development. Production readiness requires evidence for every open release blocker below, including the full engine scope already requested for this project. Passing coverage alone does not establish correctness, durability or operational suitability.

The blocker tables list open work only. Use separate worktrees and agents for independent tasks. Group related changes into larger PRs so they share a CI run. Remove a task only when its acceptance conditions pass for the reviewed implementation and its PR records the evidence. Preserve task identifiers in PR descriptions and commit messages so Git history supplies the completion record. Do not renumber remaining tasks. Split a large task into individually testable follow-up tasks before implementation and retain its original scope until all follow-ups are verified.

## Status on 24 December 2026
## Status on 27 December 2026

[PR #809](https://github.com/ChrisPulman/ReactiveDB/pull/809) implements S1–S13, T1–T5, V1–V8 and X1–X14. The [engine results](readiness-audit/EngineQualification.md) cover 26,717 library tests per target, 100% line and branch coverage, all documented C# examples and all 22 performance cases. The 12 platform CI lanes are running. ReactiveDB remains in alpha.

## Open readiness checklist

| ID | Evidence | Required before closure |
| --- | --- | --- |
| R14 [#331](https://github.com/ChrisPulman/ReactiveDB/issues/331) | [SQL witnesses](SqlConformance.md), [queries](QueryConformanceInventory.md), [review](readiness-audit/R14-review.md) | Correct SQLFRONT-01, verify operational drills and access revocation in EXTRA-06. |
| R15 [#332](https://github.com/ChrisPulman/ReactiveDB/issues/332) | [Types, functions and recovery](TypeFunctionConformanceInventory.md) | Resolve TYPES-06 mixed-list inference, STRINGS-13 percent decoding and the outstanding cases in the inventory. Verify the packaged matrix. |
| R18 [#335](https://github.com/ChrisPulman/ReactiveDB/issues/335) | [Operator inventory](vectorized-execution.md), [equivalence, cancellation and allocation](readiness-audit/R18-qualification.md) | Reconcile OPTIMIZER-09, 10, 14 and 16 with the specification and review the integrated plans. The performance gate passed. |
| R19 [#336](https://github.com/ChrisPulman/ReactiveDB/issues/336) | [Interchange](InterchangeInventory.md), [columnar formats](ColumnarFormatInventory.md), [host and security checks](#security-and-host-inventory) | Verify lost-acknowledgement recovery, outstanding host contracts, packaged Native AOT and platform support. |
| R25 [#342](https://github.com/ChrisPulman/ReactiveDB/issues/342) | [F1](readiness-audit/NodeTasks.md#status), [R01–R08](readiness-audit/R01-R08.md), [R09–R16](readiness-audit/R09-R16.md), [R17–R24](readiness-audit/R17-R24.md), [IoT](readiness-audit/IoT.md) | Review R01–R24 on one merged revision, resolve blockers, run the clean checkout, upgrade, recovery, package and CI gates and publish support and limits. |

The approved limits are [one writable database per transaction](Attachments.md) and no Arrow C stream. Joins and keyed recursion may run more slowly after spilling to enforce the memory limit.

## Security and host inventory

A partial row names the closest test and the behavior still to verify. These gaps have no approved exception.

| ID | Evidence | Remaining check |
| --- | --- | --- |
| SEC-01 | `CsvAutoQueryTests.DetectsDialect`, `FileGrantTests.MissingGrantAndOrdinaryQueryRemainDenied`, `SqlHttpIntegrationTests.RejectsRedirectWithoutDisclosingEitherUrl` | In one restricted session allow only the supplied stream and deny aliases, indirect views, paths and redirects without side effects. |
| SEC-02 | `SqlAcceptanceTests.ParameterTextStaysPrivate` | Passed on both targets, including rejected arity and log redaction. |
| SEC-03 | `SqlAcceptanceTests.JoinFailureRollsBack`, `SqlPackedJoinTests.ResourceFailuresReleaseTheJoin` | Passed on both targets, including rollback, release and a subsequent read. |
| SEC-04 | `MalformedInputFuzzTests.RecoveryRejectsCorruptCheckpointBytes`, `MalformedInputRegressionTests.RetainedCheckpointsAreInvalidData` | Keep seeded fixtures and time and memory bounds in the final run. |
| SEC-05 | `DatabaseLinkSessionTests.ReauthorizesEverySubscriptionEmission` | Revoke a SQL role after preparation across direct reads, views, watches and cached plans. A link grant covers only the remote session. |
| SEC-06 | Gap. Parquet encryption covers a different file format. | Rotate database keys with a pinned snapshot, recover interrupted writes and reject modified or transplanted pages. |
| HOST-01 | [AOT storage exchange](../tests/ReactiveDB.StorageExchange/Program.cs), `SubscriptionLifetimeTests.ConcurrentLifetimes` | Publish a single generated-row application that also subscribes and verifies the reopened schema on both targets. |
| HOST-02 | `SqlPreparedCteTests.ParameterApiUsesSuppliedSnapshot` | Re-execute through a provider after changing a dependent column and exclude stale ordinals. |
| HOST-03 | Gap. No pooled session reset witness. | Return an active connection after an exception and prove isolation of writes, variables, watches and credentials for the next borrower. |
| HOST-04 | `DatabaseLinkTests.SerializesScalarsWithoutStringification` | Verify schema and structural round trips for timestamps, decimals, Unicode, nested nulls and unsigned integers above 2^53. |
| HOST-05 | `ReconnectingDatabaseLinkTests.DoesNotReplayCommandAfterLostResponse`, `ReconnectingDatabaseLinkTests.ReportsUncertainCommandWhenClientCloses` | Drop the acknowledgement after a proven commit and check the receipt or unknown outcome and exactly one write. |
| HOST-06 | `FileAssociationTests.DesktopEntryEscapesPaths`, `FileAssociationTests.LinuxInstallsFreshAssociation`, `FileAssociationTests.LinuxUnregistersOnlyItsOwnChanges` | In an isolated desktop profile install, open a quoted path with spaces exactly once and remove the association. |

## Release acceptance evidence

Review [public API compatibility](api-compatibility.md), [query plans](query-optimization.md), [performance limits](end-to-end-benchmarks.md#ci-performance-gate) and the [security review](security-review.md) on the release candidate. Earlier audits predate grants, remote adapters and query budgets.

### Supporting evidence

| Area | Guides |
| --- | --- |
| SQL and catalog | [Generated columns](GeneratedColumns.md), [macros](SqlMacroArguments.md), [function discovery](FunctionDiscovery.md), [session settings](SessionSettings.md), [shell and diagnostics](ShellAndDiagnostics.md) |
| Types and recovery | [Extended numbers](ExtendedNumericMath.md), [collection declarations](CollectionDeclarations.md), [reduction schemas](ReductionSchemas.md), [tagged unions](TaggedUnions.md), [extension codecs](ExtensionCodecs.md) |
| Execution | [Batched scans](SqlVectorizedScans.md), [hash joins](vector-hash-join.md), [row limits](BufferLimits.md), [recursion](RecursiveLimits.md), [plan fields](explain.md) |
| Transfers | [CSV recovery](CsvRecovery.md), [HTTP objects](HttpObjects.md), [live databases](LiveDatabases.md), [Parquet pruning](ParquetPruning.md), [Arrow dictionaries](ArrowDictionaryWriting.md) |
| Storage | [Durability](durability.md), [checkpoint control](sql-checkpoints.md), [storage inspection](StorageInspection.md), [write retries](WriteRetries.md) |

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
