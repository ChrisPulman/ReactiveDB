# Interchange and extension evidence inventory

R19 inventory for chapters 17 and 19 of [TechnicalSpecification](../TechnicalSpecification.md). Chapter 18 is in [ColumnarFormatInventory](ColumnarFormatInventory.md).

For supported types, compression, streaming limits, dependencies and unsupported operations, see the capability matrices for [Excel](ExcelCapabilities.md), [Avro](AvroCapabilities.md), [ORC](OrcCapabilities.md) and [geospatial data](GeospatialCapabilities.md).

Arrow IPC stream and file reads include `LargeBinary`, `LargeUtf8` and
`FixedSizeBinary`. Managed batch re-export, including leased streams, preserves
these layouts. Ordinary schema-based writes retain their existing mappings.
`ArrowWideOffsetTests`, `ArrowFixedBinaryTests` and `ArrowWideExportTests` provide
evidence for these paths. R19 remains open for the remaining interchange and
extension cases.

Status meanings:

- **Implemented**: named TUnit tests assert the acceptance behavior.
- **Partial**: the precise gap is stated.
- **Not supported**: the capability is absent, and the cited test proves its deterministic rejection.

Paths are relative to `src/ReactiveDB/` (source) and `tests/ReactiveDB.Tests/` (tests).

## Reading caller-owned streams

Use the SQL overload of `TextReader.QueryCsvAutoAsync` with a query such as `SELECT * FROM read_csv_auto('input', header=true, sep=';', nullstr='NA', columns={'id':'INTEGER','name':'VARCHAR'})`. Both `read_csv` and `read_csv_auto` bind only the supplied reader. Column declarations map by position. Use `quote` to set the quote character and either `delim` or `sep` for the separator. Duplicate settings are rejected. For file transfers, use `COPY t FROM 'data.csv' (NULL 'NA')` and the same marker on export.

For these SQL reader functions, `ignore_errors=true` skips records with conversion or width errors. `null_padding=true` fills missing trailing fields with nulls. `rejects_limit` caps observer reports while processing continues. Quote errors remain fatal. `store_rejects=true` keeps rejects for `reactivedb_rejects()`. See [CSV recovery](CsvRecovery.md).

For JSON, pass a positive sample size for bounded inference or use `sample_size=-1` in the reader call for full discovery. The SQL setting takes precedence over the API argument. Full discovery rereads seekable streams from their initial offset and retains parsed records on forward-only streams, including compressed input. Use a positive sample size for constrained devices.

The stream overloads accepting `QueryCompression` require a positive decoded byte limit. This limits the bytes consumed by the decoder, including read-ahead. It does not bound the memory of materialized records or SQL operators. Early disposal leaves the caller's stream open.

## R19 repeated field-ID projection conformance

This optional Parquet API case belongs to R19's columnar integration scope; it does not change the chapter 17 or 19 acceptance and section counts below.

| Case | API and fixture | Required result | Evidence |
| --- | --- | --- | --- |
| R19-PARQUET-REPEATED-ID | Write nested list and map fixtures with `Parquet.WriteFieldsAsync`, then select collection and descendant field IDs together through `Parquet.ReadByFieldIdAsync`, using exact caller aliases. | A selected collection retains its whole-object shape (`ImmutableArray<object?>` for lists and `IReadOnlyList<KeyValuePair<object, object?>>` for maps). A descendant scalar or struct becomes an `ImmutableArray<object?>` at each repeated boundary, retaining entry order, nulls, empty sequences and nested levels without flattening. Map keys and values selected separately produce arrays in entry order. Whole and descendant selections coexist. Unselected siblings, including the opposite map side, are not read. Missing and ambiguous IDs and cancellation retain their existing errors. | `ParquetIdListTests`, `ParquetIdNestedListTests`, `ParquetIdMapOverlapTests`, `ParquetIdMixedCollectionTests`, `ParquetIdMapPruningTests`; existing identity and pruning checks: `ParquetFieldIdProjectionTests`, `ParquetFieldIdIdentityTests`, `ParquetFieldIdPruningTests`. |

## Architectural boundary

Stream readers are managed C# APIs over caller-owned `Stream` or `TextReader` input, and the SQLite query adapter accepts a caller-owned `SqliteSnapshot`. Their SQL source is the literal `'input'`. Separately, [file queries](SqlFileQueries.md) open local paths and globs only under an explicitly granted root. Remote URLs are unsupported.

`SqliteSnapshot.QuerySqliteAsync("SELECT * FROM sqlite_scan('input', 'readings')", token)` returns `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`. The adapter rejects paths and mixed tables. `ReadNamedRowsAsync` supplies the same logical row shape directly. `DescribeTableAsync` returns table flags and column metadata, including declaration and storage ordinals, affinity, primary-key position, rowid alias, nullability and default SQL. Named reads restore rowid aliases, reorder WITHOUT ROWID records, fill missing trailing fields from supported literal defaults and expose REAL-affinity integer storage as `double`. Stored generated values are read from the record; virtual generated values use a bounded deterministic expression subset. Arbitrary default expression evaluation remains unsupported. Raw migration widths count physical fields, including stored but excluding virtual generated columns; named widths include logical generated fields and query widths reflect the projection. See [SQLite snapshots](SqliteSnapshots.md) and [SQLite migration](SqliteMigration.md).

`SqliteMigration.ImportTablesAsync` profiles and bulk-imports selected snapshot tables, or all user tables for an empty list, into a memory or durable catalog in one atomic publication without overwriting existing tables. The importer retains primary keys, NOT NULL constraints and compatible literal defaults. It retains supported CHECK predicates over compatible numeric domains, including cross-column comparisons, exact fractional thresholds and null tests. It materializes generated columns and rebuilds supported explicit indexes over columns with binary collation. Inline and table-level UNIQUE constraints with binary collation and default or ABORT conflict behavior are supported. Inline and table-level immediate foreign keys can reference a selected table's primary or unique key with NO ACTION or RESTRICT; self-references and cycles are supported. Constraints are validated on detached tables before publication; malformed definitions or invalid supported data fail the import. Unsupported definitions are omitted and triggers are not translated. See [SQLite catalog migration](SqliteCatalogMigration.md).

The optional provider-backed `SqliteLiveMigration.ImportProjectedAsync` maps live table records through a caller-supplied `Func<IDataRecord, TRow>`. Its named `ImportAsync` alternative supplies a dictionary instead. Both use the live migration publication options; provider values and domain conversion remain application responsibilities. See [SQLite migration](SqliteMigration.md#live-migration-with-a-projected-converter).

The only SQL statements that touch files are `COPY`, `EXPORT DATABASE` and `IMPORT DATABASE`, and only after the host sets `FileTransferRoot` on `Database` or `DatabaseFile`. They reach local files under that directory only. See [sql-copy.md](sql-copy.md). Source: `SqlTransfer.cs`, `SqlTransferOptions.cs`, `SqlTransferFiles.cs`, `SqlFileAccess.cs`, `SqlExportPlan.cs`, `DatabaseTransaction.Transfer.cs`.

`SqlInterchangeRejection.cs` turns the reachable unsupported surface into stable diagnostics:

- `ATTACH` and `DETACH` raise `NotSupportedException("InterchangeUnsupported: …")`. `COPY`, `EXPORT DATABASE` and `IMPORT DATABASE` raise it too when no file transfer root is granted.
- With a root, remote paths and URLs raise `InterchangeUnsupported`, and paths outside the root or through a link raise `UnauthorizedAccessException`. `COPY FROM` accepts lists and leaf-name `*` and `?` globs; other transfer paths do not accept globs. See [sql-copy.md](sql-copy.md) for expansion and confinement rules.
- The ordinary database binder rejects SQL file readers. The explicit `QueryFilesSqlAsync` entry point supports bounded local CSV, JSON, NDJSON and Parquet readers, whole-file text and blob readers, and `glob` under a granted root. The four Parquet metadata functions work through the same path and never decode data pages (`FileParquetMetadataTests`).
- Format, lakehouse and connector sources (`read_avro`, `read_orc`, `read_xlsx`, `iceberg_scan`, `delta_scan`, `postgres_scan`, `mysql_scan`, `sqlite_scan`) raise `ExtensionNotBundled` in the general database binder. The caller-owned snapshot query adapter provides its bounded `sqlite_scan('input', table)` surface separately.

None of these messages echo paths or credentials. Proof is in `InterchangeRejectionTests.RejectsTransferStatements`, `RejectsPathTableFunctions` and `RejectsUnbundledSources`.

## Chapter 17

### Acceptance identifiers

| ID | Status | Verified tests | Gap |
| --- | --- | --- | --- |
| IO-01 | Implemented | `CsvExhaustiveSplitTests`, `CsvDifferentialTests.SeededFragmentation`, `CsvNamedOptionTests` | Every two-buffer split of the selected fixtures, seeded fragmentation, quoted newlines and explicit header handling. |
| IO-02 | Implemented | `CsvReadBoundaryTests.MalformedDataHasContext`, `SqlCopyTests.FailedLoadsAreAtomic`, `SqlCopyConversionDiagnosticsTests` | CSV conversion errors identify the target column without echoing the value. One file counts a header as the first record. Multiple files count data rows from one across files, excluding headers. |
| IO-03 | Partial | `CsvEscapeRootedTests`, `CsvEscapeBindingTests`, `CsvNamedOptionTests`, `CsvDeclaredColumnTests`, `CsvNullMarkerTests`, `FileDialectQuoteTests`, `FileDialectNullTests`, `FileDialectSkipTests`, `CsvColumnOptionTests`, `CsvCommentTests`, `CsvDateFormatTests`, `CsvDetectionTests`, `CsvOptionValidationTests` | Rooted CSV queries support header, declared columns, delimiter aliases, quote, [escape](CsvEscape.md), null marker and per-file logical-record skipping. They also support `types`, `names`, `force_not_null`, `comment`, `dateformat`, `timestampformat` and opt-in dialect and header detection with `auto_detect`. Newline, strict mode, decimal separator, `allow_quoted_nulls`, `auto_type_candidates`, multi-character delimiters and sniff output remain open. |
| IO-04 | Partial | `CsvInterchangeTests.RejectsValuesOutsideSample` (fixed Int64/Double/Boolean schema, then a column-named error without the value), `CsvInterchangeTests.KeepsPublishedSchemaAfterSample`, `CsvInferenceTests.BoundedReplay`, `CsvWidthRejectTests`, `CsvConversionRejectTests`, `CsvNullPaddingTests`, `CsvInferenceRejectTests`, `FileDialectPaddingTests`, `FileDialectRejectTests`, `FileDialectRejectLimitTests` | Rooted CSV recovery skips conversion and width errors and can report per-file rejects through `FileQueryOptions.CsvRejected`. `store_rejects=true` also keeps bounded rejects that `reactivedb_rejects()` and `reactivedb_reject_scans()` return (`CsvRejectTableTests`, `CsvRejectRetentionTests`, `CsvRejectScopeTests`, `CsvRejectFailureTests`). Invalid headers and quote errors remain fatal. See [CSV recovery](CsvRecovery.md) and [file queries](SqlFileQueries.md). |
| IO-05 | Partial | `SqlCopyListCsvTests`, `SqlCopyListJsonTests`, `SqlCopyListParquetTests`, `SqlCopyListAtomicityTests`, `FileUnionTests`, `FileDialectSampleTests` | Ordered local inputs work in `COPY FROM` and rooted table functions support path lists, globs and union by name. Rooted CSV inference supports bounded or full incremental sampling. Remote sources and broader format options remain open. |
| IO-06 | Implemented | `JsonAutoFullSampleTests`, `JsonAutoQueryTests.ReplaysRows`, `JsonInterchangeTests.DistinguishesMissingFromNullInRawMode` | Full sampling discovers late keys. Positive sample sizes intentionally freeze the schema after the prefix. |
| IO-07 | Implemented | `JsonInterchangeTests.PreservesExactNumbers`, `JsonInterchangeTests.RejectsInvalidEncoding`, `SqlCopyExactDecimalTests`, `CopyNestedNumberTests` | Signed DECIMAL(19,9) and DECIMAL(38,18) round trip through typed COPY for CSV, JSON lines and arrays. Exact decimals and wide integers use JSON number tokens, with their digits retained during typed import. |
| IO-08 | Implemented | `CsvNullMarkerTests`, `SqlCopyTests.ExportsSpecificationExamples` | COPY CSV accepts a custom NULL spelling. A quoted marker remains text. |
| IO-09 | Partial | `CompressedQueryTests`, `CsvCancellationTests.LargeFields`, `JsonObjectStreamTests.LinkedCancellation`, `ParquetExportTests.ExportPreservesDestination`, `SqlCopyTests.CancellationLeavesNoTrace` | Bounded GZip, Zstandard, Brotli and ZLib streams for CSV and JSON queries. [Text COPY](TextCompression.md) supports gzip and Zstandard in both directions. Remote upload remains open. |
| IO-10 | Partial | `SqlCopyGlobTests`, `SqlCopyTests`, `FileCsvTests`, `FileJsonTests`, `FileParquetTests`, `FilePartitionTests`, `FileUnionTests`, `PartitionPruneTests`, `PartitionPruneSchemaTests` | [File queries](SqlFileQueries.md) support rooted paths, lists, recursive globs, filename and Hive partition columns, union by name, and JSON object sources. Typed Hive partitions (`hive_types`) skip files before they are opened when the `WHERE` clause excludes their partition values. `union_by_name` still opens each file once for its columns. `COPY FROM` retains its separate leaf-glob surface. Remote sources and broader file-reader options remain open. |
| IO-11 | Partial | `SqlDatabaseTransferTests.ExportImportRoundTrip` (foreign key, sequence, indexes, views and labeled view; identical `schema.sql` and rows after import, for CSV, JSON and Parquet), `SqlDatabaseTransferTests.ImportValidatesFilesFirst` (missing data file, nothing restored), `SqlDatabaseTransferTests.ImportConflictsRollBack`, `SqlDatabaseTransferTests.RejectsInvalidManifests` | Quoted identifiers are not supported by the DDL grammar, so the quoted-table-name case cannot be expressed. |
| IO-12 | Implemented | `WholeBlobTests.EmptyFile_ReturnsEmptyBlob`, `WholeBlobTests.ReadBlob_PreservesBytesAndMetadata`, `WholeFilePatternTests.RejectsMissingAndForbiddenPaths`, `WholeFileMetadataTests`, `WholeFileLimitsTests` | Rooted `read_text` and `read_blob` queries accept paths, lists and globs, return file metadata, and apply a configurable per-file byte limit. Empty files, embedded NUL and unmatched globs have separate assertions. Remote access remains open under IO-14. |
| IO-13 | Partial | `CompressedQueryTests` | GZip and Zstandard tests cover corrupt checksums, truncated trailers, empty files and decoded byte limits. Exhaustive corruption and truncation across codecs remain open. Parquet corruption is covered in chapter 18. |
| IO-14 | Partial | [HTTP objects](HttpObjects.md), `HttpObjectVersionTests`, `HttpObjectOrcTests`, `HttpObjectLoopbackTests` | Explicit streams validate each HTTP range against a strong ETag or retain a bounded full response. Create-only staged PUTs publish a version-bound manifest last. `HttpExportFailureTests` and `HttpExportRoundTripTests` verify visibility. Paginated ListObjectsV2 reads validate complete pages and use the SQL glob matcher. `HttpListingPageTests` and `HttpListingVersionTests` cover pagination and pinned opens. SQL URL arguments remain open. |

### Section contracts

`COPY FROM` accepts local lists and leaf-name globs under the transfer root. It streams rows across inputs as one atomic INSERT, with CSV headers applied per file. The details and limits are in [sql-copy.md](sql-copy.md).

Section 17.4 describes the CSV formatter itself. The enclosing [COPY transport](TextCompression.md)
adds gzip and Zstandard compression independently of the formatter for both
CSV and JSON. The same transport handles rooted text table functions.

| Section | Status | Evidence | Gap |
| --- | --- | --- | --- |
| 17.2 resolution and ownership | Partial | Caller streams stay open. Sampling replays non-seekable input once (`CsvAutoReplayReader.cs`; `CsvAutoQueryTests.FragmentedReplay`, `CsvAutoQueryTests.StopsEarly`, `CsvAutoQueryTests.LinkedCancellation`). Rooted file queries accept paths, lists, globs and Hive partitions. | File contents are not snapshot isolated, and remote sources remain unavailable. |
| 17.3 CSV read and inference | Partial | `CsvInferenceExtensions.cs`. Tests: `CsvInferenceTests.InfersScalars`, `CsvAutoQueryTests.DetectsDialect`, `CsvInterchangeTests.AmbiguousDatesRemainText` (only ISO dates infer, so `01/02/2024` stays text), `CsvInterchangeTests.RejectsValuesOutsideSample`, `CsvInferenceRejectTests`, `CsvNullPaddingTests`, `FileDialectSampleTests` | Rooted CSV queries support `sample_size`, including full incremental discovery with `-1`, alongside dialect and recovery options. `types`, `names`, `force_not_null`, `comment`, date layouts and `auto_detect` are supported for rooted queries. Decimals infer as double unless `types` declares them. No sniff output. |
| 17.4 CSV writing | Partial | `Csv.cs`, `SqlTransferFiles.cs`. Tests: `CsvTests.RoundTrip`, `CsvDialectTests.RoundTrip`, `CsvDictionariesTests.RoundTrip`, `CsvRoundtripGeneratedTests.GeneratedRecordsRoundtrip`, `SqlCopyTests.RoundTripsEveryFormat` | COPY TO supports `HEADER`, `DELIMITER`, `NULL` and `QUOTE`, and writes canonical `CAST … AS VARCHAR` text. The default null spelling is an empty unquoted field. No forced quoting, newline, temporal format, encoding or compression options. |
| 17.5 JSON | Partial | `JsonObjectStream.cs` accepts one leading UTF-8 BOM and rejects invalid UTF-8. The parser depth bound of 64 applies to raw objects and inference alike. [Nested JSON COPY](NestedJsonCopy.md) reads and writes lists, arrays, tuples, structs, unions and scalar-key maps in JSON Lines or array form. `CopyNestedListTests`, `CopyNestedStructTests`, `CopyNestedMapTests`, `CopyNestedTaggedTests`, `CopyNestedColumnsTests` and `CopyNestedAtomicTests` cover shapes, duplicate handling and failure atomicity. | Depth is not configurable. Top-level row fields use case-insensitive last-value-wins handling, while nested declared structs, unions and maps reject duplicates under their respective name rules. Unsupported complex map keys remain unavailable. |
| 17.6 COPY and database transfer | Partial | `SqlCopyTests` and `SqlDatabaseTransferTests` (all tests), `SqlCopyDirectoryGrammarTests`, `SqlCopyPartitionTests`, `SqlCopyPublicationTests`, `samples/Smoke/TransferChecks.cs` (Native AOT) | COPY TO supports Hive-partitioned CSV, JSON and Parquet output, append-only batches and explicit directory replacement. File-return mode and error skipping remain open. EXPORT covers SQL tables, indexes, sequences and views; host-registered typed tables are rejected. |
| 17.7 remote, compression, whole file | Partial | `BlobReadQueryExtensions.cs`, `BlobReadQueryTests.TextMetadata` (strict UTF-8, byte limit) | Compressed CSV and JSON input is available through `CompressedQueryExtensions.cs`. Local CSV and JSON COPY supports gzip and Zstandard. Use explicit [HTTP streams](HttpObjects.md) for compatible readers. Remote SQL paths remain open. |
| 17.8 rejects and diagnostics | Partial | `CsvReadBoundaryTests.MalformedDataHasContext` (record and field), JSON path in `JsonAutoColumn.cs`, column-named CSV inference errors, `CsvWidthRejectTests`, `CsvConversionRejectTests`, `CsvInferenceRejectTests`, `FileDialectRejectTests`, `FileDialectRejectLimitTests` | Rooted CSV queries report execution rejects with relative file path and per-file logical record and field numbers, subject to a per-file `rejects_limit`. Stored rejects carry the stable codes `CSV_CONVERSION`, `CSV_TOO_FEW_FIELDS` and `CSV_TOO_MANY_FIELDS`. Invalid headers and quote errors remain fatal. |

Counts for chapter 17:

- Acceptance IDs: 5 implemented, 6 partial, 3 not supported.
- Sections: 0 implemented, 7 partial, 0 not supported.

## Chapter 19

### R19 SQLite WAL snapshots

Section 19.5.2 specifies immutable database and WAL pair reads through `SqliteSnapshot.OpenWalAsync` and migration through the existing snapshot APIs. The path overload requires the adjacent `-wal` and rejects an adjacent `-journal`. Both database header versions must be 2. An empty WAL is accepted and an invalid WAL header is rejected. Invalid frame checksums or salts, partial frames and uncommitted tails leave the snapshot at the last valid commit. The caller supplies a consistent immutable pair. Live file locking is outside the API guarantee. Standalone snapshot safeguards remain in force.

`SqliteWalSnapshotTests` reads an offline fixture created by SQLite. `SqliteWalDurableTests` checks atomic and batched imports through journal replay and checkpoint recovery. Header, reader, page, index, path and stream tests cover invalid input, transaction boundaries, ownership and cancellation. The chapter 19 acceptance and section counts below remain unchanged.

### Acceptance identifiers

| ID | Status | Verified tests | Gap |
| --- | --- | --- | --- |
| EXT-01 | Implemented | `StaticExtensionLifecycleTests.LoadsOnceAndDisposesInReverseOrder`, `DatabaseExtensionCommandTests.MemoryActivation` (repeated INSTALL/LOAD/FORCE INSTALL, one activation, catalog version unchanged), `StaticExtensionCommandDispatcherTests.InstallationAndLoading` | — |
| EXT-02 | Implemented | `InterchangeRejectionTests.RejectsUnbundledExtensions` (`ExtensionNotBundled` for httpfs, iceberg, delta, postgres and missing_extension, with no installation and no version change), `InterchangeRejectionTests.RejectsDynamicExtensions` (`DynamicExtensionUnsupported` for `'remote/plugin.dll'`, URLs and `plugin.dll`), `SqlExtensionCommandTests.Invalid` | — |
| EXT-03 | Partial | `StaticExtensionLifecycleTests.FailureRollsBackStaging`, `StaticExtensionLifecycleTests.CancellationRollsBack`, `StaticExtensionCatalogSnapshotTests.FailedActivation` | Rollback is per descriptor. There is no per-function registration failure fixture. |
| EXT-04 | Partial | `ApplicationScalarVolatilityTests`, `ApplicationScalarOrderingTests`, `ApplicationScalarNullTests`, `ApplicationScalarCancellationTests` | [Application scalars](application-scalar-extensions.md) use the reserved `app_` prefix. The strict fixture uses `app_double_it`. Vector callbacks and nonprimitive types remain open. |
| EXT-05 | Not supported | — | No aggregate UDF contract. Unreachable. |
| EXT-06 | Implemented | `ApplicationTableEquivalenceTests`, `ApplicationTableCancellationTests` | Partial comparison hints, engine residual filtering, cancellation and disposal. |
| EXT-07 | Not supported | `InterchangeRejectionTests.RejectsTransferStatements` (`ATTACH`), `InterchangeRejectionTests.RejectsUnbundledSources` (`postgres_scan`, `mysql_scan`, `sqlite_scan`) | SQL connectors to external engines remain unavailable. [Connection-local attachments](Attachments.md) cover native databases. See [provider-backed C# adapters](LiveDatabases.md) for external databases. |
| EXT-08 | Partial | `SqlSpatialIntegrationTests.DocumentedPointIntersection`, `SqlSpatialIntegrationTests.CoordinatePredicates` (boundary containment is false, intersection is true), `SpatialEnvelopeIndexTests.MatchesScan`, `SpatialJoinTests.MatchesScan` | Indexed and sequential results are compared only at component level. No SQL R-tree. |
| EXT-09 | Implemented | `SqlFtsLifecycleTests`, `SqlFtsRecoveryTests`, `SqlFtsStorageTests`, `SqlFtsSnapshotTests`, `FullTextExhaustiveReferenceTests.SpecificationArticleAcceptance` | [SQL full-text search](SqlFullText.md) rebuilds the versioned index from committed rows during recovery. |
| EXT-10 | Partial | `ApproximateVectorGraphTests.FixtureRecall`, `ApproximateVectorGraphTests.GraphOwnsInputAndValidatesQuery`, `ExactVectorIndexDifferentialTests.ExhaustiveRanking` | Not exposed in SQL. No persisted graph version or reopen. |
| EXT-11 | Partial | `SqlCollationTests.Policies`, `CollateBindingTests.Columns` | No `icu` descriptor, pinned locale data or index invalidation. |
| EXT-12 | Not supported | `InterchangeRejectionTests.RejectsUnbundledSources` (`iceberg_scan`, `delta_scan`), `InterchangeRejectionTests.RejectsUnbundledExtensions` (`iceberg`, `delta`) | No lakehouse adapters. |
| EXT-13 | Partial | `HttpExportLoopbackTests`, `HttpExportCommitTests` | Explicit staged HTTP uploads are available. Remote SQL COPY remains unsupported. |
| EXT-14 | Not supported | — | No per-application extension AOT publish matrix. The packaged Native AOT consumer covers bundled spatial only. |

### Section contracts

Section 17.4 describes the CSV formatter itself. The enclosing [COPY transport](TextCompression.md)
adds gzip and Zstandard compression independently of the formatter for both
CSV and JSON. The same transport handles rooted text table functions.

| Section | Status | Evidence | Gap |
| --- | --- | --- | --- |
| 19.1 boundary | Partial | `DatabaseExtensionFactory.cs`, `SqlExtensions.cs` | Extension state is not persisted in `.dbrx`. |
| 19.2 registry | Partial | `StaticExtensionRegistry.cs`, `StaticExtensionDescriptor.cs`. Tests: `StaticExtensionRegistryTests.InvalidGraphs`, `StaticExtensionRegistryTests.InvalidDescriptors` | Descriptors are hand-written, not source-generated, and internal. |
| 19.2.1 INSTALL/LOAD | Implemented | EXT-01 and EXT-02 tests, `DatabaseExtensionCommandTests.FileFailures` | — |
| 19.2.2 catalog relation | Partial | `SqlExtensionCatalog.cs`. Tests: `SqlExtensionCatalogTests.QueriesCapturedMetadata`, `ExtensionCatalogVisibilityTests.CapturesBeforeEnumeration` | `failure_code` is never populated by the dispatcher. No persisted-object dependency error. |
| 19.3 governance | Partial | `ExtensionHostPolicy.cs`, `ExtensionResourceBudget.cs`. Tests: `ExtensionHostPolicyTests.GrantsAndSnapshots`, `ExtensionHostAsyncTests.HeldLeaseAndRollback` | The policy is not wired into activation. No path, endpoint or secret services. |
| 19.4.1 scalar UDF | Partial | EXT-04 | SQL registration on in-memory databases. Vector execution and additional types remain open. |
| 19.4.2 aggregate UDF | Not supported | — | Unreachable. |
| 19.4.3 table UDF | Partial | `ApplicationTableBindingTests`, `ApplicationTableRowsTests` | [Fixed-schema asynchronous scans](application-table-extensions.md). Partition-local state and planner use of estimates remain open. |
| 19.5 connectors and languages | Not supported | EXT-07 | — |
| 19.6 spatial | Partial | WKT, WKB and GeoJSON: `WktGeometryTests.RoundTrip`, `WkbGeometryTests.RejectsInvalid`, `SqlSpatialGeoJsonTests.RoundTrip`. Transforms: `SqlSpatialTransformTests.Shapes`. Geodesics: `EllipsoidGeodesicTests.DeclaredModels`. | Predicates are point-against-polygon. Small built-in CRS set. In-memory envelope index only. |
| 19.7 full text | Partial | EXT-09 | Main-schema indexes support inline and table-backed stopwords, Porter stemming, field selection and configurable BM25 ranking. Additional language stemmers remain open. |
| 19.8 vectors | Partial | `VectorTests.Metrics`, `VectorTests.Invalid`, EXT-10 | No SQL index or persistence. |
| 19.9 locale | Partial | EXT-11 | Built-in collations only. |
| 19.10 adapters and lakehouse | Not supported | EXT-12 | — |
| 19.11 advanced families | Partial | Built-in HLL and recursive CTEs only | No custom-type, sketch-merge or experimental-flag contracts. |

Chapter 19 tracks 14 acceptance cases and 15 specification sections separately. Passing the EXT-06 scan fixture leaves the broader table-function contract in section 19.4.3 partially implemented.

The optional Avro managed API reads and writes named record, enum and fixed references and recursive values within its depth bound. [Logical readers and writers](AvroInterchange.md#opt-in-logical-types) cover calendar, timestamp, UUID, duration and exact decimal annotations. The AvroLogical test suites verify wire encodings, invalid annotation fallback and nested values across all four codecs. `AvroNamespaceTests`, `AvroRecursiveTests`, `AvroRecursiveLimitTests` and `AvroNamedWireTests` provide evidence for name resolution, recursion limits and wire interoperability. The managed reader and writer handle uncompressed, DEFLATE, Snappy and Zstandard blocks. Tests include independent Snappy and Zstandard wire fixtures, invalid checksums, excessive expansion and mixed-codec Iceberg traversal. The [union API](AvroInterchange.md#union-values) preserves general branch indexes and the unwrapped nullable-pair representation. Independent fixtures cover wire tags, named alternatives, malformed input and recursive depth. This managed API does not change the SQL source status or the chapter inventory above.

## Known limits

The list below covers gaps in the full SQL contracts. Fixed-schema application table functions are available through [registered readers](application-table-extensions.md). Optional adapters have a separate API and validation scope.

- External database connectors (PostgreSQL, MySQL, SQLite) and `ATTACH`/`DETACH` (`InterchangeUnsupported` / `ExtensionNotBundled`).
- Avro, ORC, XLSX, Iceberg and Delta SQL sources (`ExtensionNotBundled`). The [Excel package](ExcelInterchange.md) discovers worksheets, reads one or all sheets and writes multi-sheet XLSX workbooks through caller-owned streams. The separate [Avro package](AvroInterchange.md) supports streaming container import and export through its managed API. The [ORC package](OrcInterchange.md) reads uncompressed, zlib, Snappy, LZO, LZ4 and Zstandard files.
- Parquet decryption (encrypted files are rejected; see [ColumnarFormatInventory](ColumnarFormatInventory.md)).
- The Arrow C Stream bridge.
- Extend public scalar registration to vectors and add aggregate and table functions (EXT-04 to EXT-06).
- ICU locale data (EXT-11).
- URL arguments to SQL readers and `COPY`; glob paths for transfer operations other than `COPY FROM` (`InterchangeUnsupported`).

R19 also tracks optional integrations and the unresolved columnar and extension requirements.

Still open, for a later change:

- Complete vector and spatial index coverage and the remaining full-text analyzer options (EXT-08 to EXT-10).
- A per-application extension AOT test (EXT-14).
