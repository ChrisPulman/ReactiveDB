# Interchange and extension evidence inventory

R19 inventory for chapters 17 and 19 of [TechnicalSpecification](../TechnicalSpecification.md). Baseline is `83206324233e16784fadda41b5bdca881f054060` plus the R19 changes on branch `chrispulman-r19-interchange-inventory`. Chapter 18 is in [ColumnarFormatInventory](ColumnarFormatInventory.md).

Status meanings:

- **Implemented**: named TUnit tests assert the acceptance behavior.
- **Partial**: the precise gap is stated.
- **Not supported**: the capability is absent, and the cited test proves its deterministic rejection.

Paths are relative to `src/ReactiveDB/` (source) and `tests/ReactiveDB.Tests/` (tests).

## Architectural boundary

Every interchange reader is a managed C# extension over a caller-owned `Stream` or `TextReader`. The SQL source must be the literal `'input'`. The engine itself never opens a path, glob or URL.

`SqlInterchangeRejection.cs` turns the reachable unsupported surface into stable diagnostics:

- `COPY`, `EXPORT DATABASE`, `IMPORT DATABASE`, `ATTACH` and `DETACH` raise `NotSupportedException("InterchangeUnsupported: …")`.
- The SQL file readers (`read_csv*`, `read_json*`, `read_ndjson*`, `read_text`, `read_blob`, `read_parquet` and the Parquet metadata functions) raise `NotSupportedException` when they reach the database binder.
- Format, lakehouse and connector sources (`read_avro`, `read_orc`, `read_xlsx`, `iceberg_scan`, `delta_scan`, `postgres_scan`, `mysql_scan`, `sqlite_scan`) raise `ExtensionNotBundled`.

None of these messages echo paths or credentials. Proof is in `InterchangeRejectionTests.RejectsTransferStatements`, `RejectsPathTableFunctions` and `RejectsUnbundledSources`.

## Chapter 17

### Acceptance identifiers

| ID | Status | Verified tests | Gap |
| --- | --- | --- | --- |
| IO-01 | Partial | `CsvReadBoundaryTests.QuotedFieldsAcrossReads`, `CsvDifferentialTests.SeededFragmentation`, `CsvReadBoundaryTests.FinalTerminators`, `CsvTests.Boundaries` | Splits are seeded, not exhaustive over every two-buffer split. Header use goes through `CsvDictionaries`, not SQL `header=true`. |
| IO-02 | Partial | `CsvReadBoundaryTests.MalformedDataHasContext`, `CsvTests.InvalidInput` | The insert half needs COPY FROM, which is not supported. |
| IO-03 | Partial | `CsvQueryTests.QueriesReader` (empty quoted vs unquoted null), `CsvInterchangeTests.RejectsReaderOptions` | SQL `header`/`columns` options are rejected rather than applied. |
| IO-04 | Partial | `CsvInterchangeTests.RejectsValuesOutsideSample` (fixed Int64/Double/Boolean schema, then a column-named error without the value), `CsvInterchangeTests.KeepsPublishedSchemaAfterSample`, `CsvInferenceTests.BoundedReplay` | No `ignore_errors` and no reject capture. |
| IO-05 | Not supported | `InterchangeRejectionTests.RejectsPathTableFunctions` | Multi-file and union-by-name reads need path binding. |
| IO-06 | Partial | `JsonAutoQueryTests.ReplaysRows` (array mode, absent key gives null), `JsonAutoQueryTests.TypedValues` (nested array kept as one value), `JsonInterchangeTests.DistinguishesMissingFromNullInRawMode` | No full-file sampling (`sample_size = -1`). Keys first seen after the sample are dropped. |
| IO-07 | Partial | `JsonInterchangeTests.PreservesExactNumbers` (`9007199254740993` as Int64, `1234567890.123456789` as decimal), `JsonInterchangeTests.RejectsInvalidEncoding` (invalid UTF-8, overlong, surrogate, repeated BOM), `JsonObjectStreamTests.Validates` | No relational JSON writer, so no write/reread. |
| IO-08 | Not supported | `InterchangeRejectionTests.RejectsTransferStatements` (`COPY … TO`) | No COPY and no JSON array writer. |
| IO-09 | Partial | `CsvCancellationTests.LargeFields`, `CsvInferenceTests.Guards`, `JsonObjectStreamTests.LinkedCancellation`, `ParquetWriteTests.CancelledStreamWriteLeavesOpenPartialOutput`, `ParquetExportTests.ExportPreservesDestination` | No CSV/JSON decompression, remote upload or COPY transaction. |
| IO-10 | Not supported | `InterchangeRejectionTests.RejectsPathTableFunctions` | No globs, Hive partitions or filename columns. |
| IO-11 | Not supported | `InterchangeRejectionTests.RejectsTransferStatements` (`EXPORT DATABASE`, `IMPORT DATABASE`) | Native `.dbrx` stream backup is not logical export. |
| IO-12 | Partial | `BlobReadQueryTests.Binary` (zero-length content), `BlobReadQueryTests.EnumerationToken`, `BlobReadQueryTests.Invalid` | Single stream only. No glob semantics. |
| IO-13 | Not supported | — | CSV and JSON have no compression layer, so nothing is reachable. Parquet codec corruption is covered in chapter 18. |
| IO-14 | Not supported | `InterchangeRejectionTests.RejectsPathTableFunctions` (URL arguments) | No remote adapters. |

### Section contracts

| Section | Status | Evidence | Gap |
| --- | --- | --- | --- |
| 17.2 resolution and ownership | Partial | Caller streams stay open. Sampling replays non-seekable input once (`CsvAutoReplayReader.cs`; `CsvAutoQueryTests.FragmentedReplay`, `CsvAutoQueryTests.StopsEarly`, `CsvAutoQueryTests.LinkedCancellation`). | Paths, lists, globs, partitions and access roots are not available (rejected). |
| 17.3 CSV read and inference | Partial | `CsvInferenceExtensions.cs`. Tests: `CsvInferenceTests.InfersScalars`, `CsvAutoQueryTests.DetectsDialect`, `CsvInterchangeTests.AmbiguousDatesRemainText` (only ISO dates infer, so `01/02/2024` stays text), `CsvInterchangeTests.RejectsValuesOutsideSample` | No SQL options: `delim`/`sep`, `nullstr`, `columns`, `types` and `sample_size` are all rejected (`CsvInterchangeTests.RejectsReaderOptions`). Decimals infer as double. No escape or comment options. No sniff output. |
| 17.4 CSV writing | Partial | `Csv.cs`. Tests: `CsvTests.RoundTrip`, `CsvDialectTests.RoundTrip`, `CsvDictionariesTests.RoundTrip`, `CsvRoundtripGeneratedTests.GeneratedRecordsRoundtrip` | Fixed policy (null is an empty unquoted field, empty string is `""`). No null spelling, quoting, newline or temporal options, and no COPY TO. |
| 17.5 JSON | Partial | `JsonObjectStream.cs` accepts one leading UTF-8 BOM and rejects invalid UTF-8. The parser depth bound of 64 applies to raw objects and inference alike. Tests: `JsonInterchangeTests.AcceptsLeadingByteOrderMark`, `JsonInterchangeTests.RejectsInvalidEncoding`, `JsonInterchangeTests.BoundsDepth`, `JsonObjectStreamTests.Rejects` (size bound), `JsonLinesTests.BoundedGrowth` | No relational writer or array output. Depth is not configurable. Duplicate keys resolve as case-insensitive last-wins, which is untested. |
| 17.6 COPY and database transfer | Not supported | `InterchangeRejectionTests.RejectsTransferStatements` | `TableIngestionExtensions.IngestAsync` is a C# API that commits per chunk. |
| 17.7 remote, compression, whole file | Partial | `BlobReadQueryExtensions.cs`, `BlobReadQueryTests.TextMetadata` (strict UTF-8, byte limit) | No remote or compression support. |
| 17.8 rejects and diagnostics | Partial | `CsvReadBoundaryTests.MalformedDataHasContext` (record and field), JSON path in `JsonAutoColumn.cs`, column-named CSV inference errors | No reject tables, `ignore_errors` or stable error-code catalog. |

Counts for chapter 17:

- Acceptance IDs: 0 implemented, 8 partial, 6 not supported.
- Sections: 0 implemented, 6 partial, 1 not supported.

## Chapter 19

### Acceptance identifiers

| ID | Status | Verified tests | Gap |
| --- | --- | --- | --- |
| EXT-01 | Implemented | `StaticExtensionLifecycleTests.LoadsOnceAndDisposesInReverseOrder`, `DatabaseExtensionCommandTests.MemoryActivation` (repeated INSTALL/LOAD/FORCE INSTALL, one activation, catalog version unchanged), `StaticExtensionCommandDispatcherTests.InstallationAndLoading` | — |
| EXT-02 | Implemented | `InterchangeRejectionTests.RejectsUnbundledExtensions` (`ExtensionNotBundled` for httpfs, iceberg, delta, postgres and missing_extension, with no installation and no version change), `InterchangeRejectionTests.RejectsDynamicExtensions` (`DynamicExtensionUnsupported` for `'remote/plugin.dll'`, URLs and `plugin.dll`), `SqlExtensionCommandTests.Invalid` | — |
| EXT-03 | Partial | `StaticExtensionLifecycleTests.FailureRollsBackStaging`, `StaticExtensionLifecycleTests.CancellationRollsBack`, `StaticExtensionCatalogSnapshotTests.FailedActivation` | Rollback is per descriptor. There is no per-function registration failure fixture. |
| EXT-04 | Partial | `BoundScalarFunctionTests.Execution` (strict-null bypass and volatility) | `BoundScalarFunction` and `ScalarDispatchRegistry` are internal and not bound by SQL. There is no public UDF registration. |
| EXT-05 | Not supported | — | No aggregate UDF contract. Unreachable. |
| EXT-06 | Not supported | `InterchangeRejectionTests.RejectsUnbundledSources` (unknown table sources are deterministic) | No table-function UDF contract. |
| EXT-07 | Not supported | `InterchangeRejectionTests.RejectsTransferStatements` (`ATTACH`), `InterchangeRejectionTests.RejectsUnbundledSources` (`postgres_scan`, `mysql_scan`, `sqlite_scan`) | No connectors. |
| EXT-08 | Partial | `SqlSpatialIntegrationTests.DocumentedPointIntersection`, `SqlSpatialIntegrationTests.CoordinatePredicates` (boundary containment is false, intersection is true), `SpatialEnvelopeIndexTests.MatchesScan`, `SpatialJoinTests.MatchesScan` | Indexed and sequential results are compared only at component level. No SQL R-tree. |
| EXT-09 | Partial | `FullTextExhaustiveReferenceTests.SpecificationArticleAcceptance`, `Bm25PostingIndexTests.Articles`, `FullTextIndexCatalogTests.Lifecycle` | No `PRAGMA create_fts_index` or `match_bm25` SQL. No checkpoint or reopen persistence. |
| EXT-10 | Partial | `ApproximateVectorGraphTests.FixtureRecall`, `ApproximateVectorGraphTests.GraphOwnsInputAndValidatesQuery`, `ExactVectorIndexDifferentialTests.ExhaustiveRanking` | Not exposed in SQL. No persisted graph version or reopen. |
| EXT-11 | Partial | `SqlCollationTests.Policies`, `CollateBindingTests.Columns` | No `icu` descriptor, pinned locale data or index invalidation. |
| EXT-12 | Not supported | `InterchangeRejectionTests.RejectsUnbundledSources` (`iceberg_scan`, `delta_scan`), `InterchangeRejectionTests.RejectsUnbundledExtensions` (`iceberg`, `delta`) | No lakehouse adapters. |
| EXT-13 | Not supported | `InterchangeRejectionTests.RejectsTransferStatements` (`COPY … TO`) | No remote writes. |
| EXT-14 | Not supported | — | No per-application extension AOT publish matrix. The packaged Native AOT consumer covers bundled spatial only. |

### Section contracts

| Section | Status | Evidence | Gap |
| --- | --- | --- | --- |
| 19.1 boundary | Partial | `DatabaseExtensionFactory.cs`, `SqlExtensions.cs` | Extension state is not persisted in `.dbrx`. |
| 19.2 registry | Partial | `StaticExtensionRegistry.cs`, `StaticExtensionDescriptor.cs`. Tests: `StaticExtensionRegistryTests.InvalidGraphs`, `StaticExtensionRegistryTests.InvalidDescriptors` | Descriptors are hand-written, not source-generated, and internal. |
| 19.2.1 INSTALL/LOAD | Implemented | EXT-01 and EXT-02 tests, `DatabaseExtensionCommandTests.FileFailures` | — |
| 19.2.2 catalog relation | Partial | `SqlExtensionCatalog.cs`. Tests: `SqlExtensionCatalogTests.QueriesCapturedMetadata`, `ExtensionCatalogVisibilityTests.CapturesBeforeEnumeration` | `failure_code` is never populated by the dispatcher. No persisted-object dependency error. |
| 19.3 governance | Partial | `ExtensionHostPolicy.cs`, `ExtensionResourceBudget.cs`. Tests: `ExtensionHostPolicyTests.GrantsAndSnapshots`, `ExtensionHostAsyncTests.HeldLeaseAndRollback` | The policy is not wired into activation. No path, endpoint or secret services. |
| 19.4.1 scalar UDF | Partial | EXT-04 | Internal only. |
| 19.4.2 aggregate UDF | Not supported | — | Unreachable. |
| 19.4.3 table UDF | Not supported | `InterchangeRejectionTests.RejectsUnbundledSources` | — |
| 19.5 connectors and languages | Not supported | EXT-07 | — |
| 19.6 spatial | Partial | WKT, WKB and GeoJSON: `WktGeometryTests.RoundTrip`, `WkbGeometryTests.RejectsInvalid`, `SqlSpatialGeoJsonTests.RoundTrip`. Transforms: `SqlSpatialTransformTests.Shapes`. Geodesics: `EllipsoidGeodesicTests.DeclaredModels`. | Predicates are point-against-polygon. Small built-in CRS set. In-memory envelope index only. |
| 19.7 full text | Partial | EXT-09 | No SQL surface or persistence. |
| 19.8 vectors | Partial | `VectorTests.Metrics`, `VectorTests.Invalid`, EXT-10 | No SQL index or persistence. |
| 19.9 locale | Partial | EXT-11 | Built-in collations only. |
| 19.10 adapters and lakehouse | Not supported | EXT-12 | — |
| 19.11 advanced families | Partial | Built-in HLL and recursive CTEs only | No custom-type, sketch-merge or experimental-flag contracts. |

Counts for chapter 19:

- Acceptance IDs: 2 implemented, 6 partial, 6 not supported.
- Sections: 1 implemented, 10 partial, 4 not supported.

## Scope decisions required

These are outside a pure-C# embedded engine, or each is a large separate design. They are listed with their current tested rejection.

- SQL file paths, globs, Hive partitions and remote HTTP or object storage for every reader (`InterchangeUnsupported`).
- `COPY FROM/TO` and `EXPORT/IMPORT DATABASE` (`InterchangeUnsupported`).
- PostgreSQL, MySQL and SQLite connectors, plus `ATTACH` (`InterchangeUnsupported` / `ExtensionNotBundled`). Managed wire-protocol drivers would be required.
- Avro, ORC, spreadsheet, Iceberg and Delta adapters (`ExtensionNotBundled`).
- Public scalar, aggregate and table UDF registration (EXT-04–06).
- SQL surfaces and `.dbrx` persistence for full-text, vector and spatial indexes (EXT-08–10).
- Pinned ICU-grade collation data (EXT-11).
- External language workers (19.5).
