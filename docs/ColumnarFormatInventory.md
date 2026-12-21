# Columnar format evidence inventory

R19 inventory for chapter 18 of [TechnicalSpecification](../TechnicalSpecification.md). Baseline is `83206324233e16784fadda41b5bdca881f054060` plus the R19 changes on branch `chrispulman-r19-interchange-inventory`.

Status meanings:

- **Implemented**: source and named TUnit tests were inspected and the acceptance behavior is asserted.
- **Partial**: the precise gap is stated.
- **Not supported**: the capability is absent, and the cited test proves its deterministic rejection.

Paths are relative to `src/ReactiveDB/` (source) and `tests/ReactiveDB.Tests/` (tests).

Every reader is bound to a caller-supplied stream named `'input'`. Paths, globs and URLs in SQL are rejected by design (`SqlInterchangeRejection.cs`, `InterchangeRejectionTests.RejectsPathTableFunctions`). This scope decision affects every acceptance case written with a file path.

## Acceptance identifiers

| ID | Status | Source | Verified tests | Remaining gap |
| --- | --- | --- | --- | --- |
| PARQUET-01 | Partial | `Parquet.Query.cs`, `Parquet.QuerySchema.cs`, `Parquet.FileMetadata.cs` | `ParquetSchemaFidelityTests.EmptyResultKeepsSchema` (`count(*)` = 0 over `read_parquet('input')` plus every declared field from `parquet_schema`), `ParquetFileMetadataTests.ReadsEmptyFile`, `ParquetSchemaQueryTests.QueriesNestedEmptySchema` | Uses stream binding, not `read_parquet('empty.parquet')`. Path binding needs a scope decision. |
| PARQUET-02 | Partial | `Parquet.ReadDecimal.cs`, `Parquet.ReadTimestamp.cs`, `Parquet.ReadUuid.cs`, `Parquet.Write.Logical.cs` | `ParquetDecimalTests.ExactRepresentation`, `ParquetTimestampTests.Units`, `ParquetUuidTests.NetworkOrder`, `ParquetWriteUuidTests.Roundtrip`, `ParquetSchemaFidelityTests.RoundTripsEveryWritableType` (UINT64 maximum, UUID, zero bytes, every codec) | See ParquetWriteTypesTests for DECIMAL and TIMESTAMP round trips. Nanoseconds beyond CLR ticks need a dedicated value type. |
| PARQUET-03 | Implemented | `ParquetNestedRows.cs`, `Parquet.FieldIdProjection.cs`, `ParquetIdentifierPaths.cs` | `ParquetIdListTests.RoundTripsNullableIntegers` checks null, empty and `[NULL, 7]` after writing and rereading. `ParquetFieldIdPruningTests.SkipsDeniedListStructSibling` rejects any read overlapping the excluded chunk. `ParquetIdMapPruningTests` guards each side of a map. | — |
| PARQUET-04 | Partial | `Parquet.Pruning.cs`, `Parquet.BloomProbe.cs`, `ParquetBloomFilter.cs` | `ParquetPruningTests.SkipsOnlyExcludedData`, `ParquetPruningTests.FallsBackForMalformedStatistics`, `ParquetBloomFilterTests.RoundTrip` | Pruning covers single signed-integer equality only. No pushdown toggle, skipped-group diagnostics, or Bloom-driven skipping in SQL. |
| PARQUET-05 | Implemented | `ParquetPages.cs`, `ParquetReadBudget.cs` | `ParquetChecksumLocationTests` checks the zero-based page ordinal and byte offset. `ParquetDecodeAllocationTests.RejectsExpansionBeforeAllocatingPayload` bounds allocation for an oversized expansion. `ParquetSqlLimitTests` covers row group pruning and explicit field aliases. | — |
| PARQUET-06 | Partial | `ParquetPages.cs`, `ParquetRle.cs`, `ParquetDeltaBinary.cs`, `ParquetDeltaBytes.cs`, `ParquetByteStreamSplit.cs`, codec files | `ParquetPagesTests.ReadsFixtures`, `ParquetPagesTests.RejectsMalformedEncoding`, `ParquetDeltaBinaryTests.InvalidHeaders`, `ParquetLevelsTests.Malformed`, `ParquetZstandardTests.Frames` | Evidence is per component. There is no single codec × page version × encoding matrix over independent fixtures. |
| PARQUET-07 | Implemented | `Parquet.KeyValueMetadata.Query.cs`, `Parquet.QueryMetadata.cs` | `ParquetKeyValueMetadataQueryTests.QueriesEntries` (`SELECT * … ORDER BY ordinal` keeps duplicate key `6B` in footer order), `ParquetStatisticsSqlTests.ProjectsStatistics` (every absent statistic column is SQL NULL, with no page decode) | Column names follow the `stats_*` convention. |
| PARQUET-08 | Implemented | `Parquet.Write.cs`, `Parquet.Export.cs` | `ParquetWriteTests.CancelledStreamWriteLeavesOpenPartialOutput` (OCE after the first row group, stream still open, no trailing footer, reread fails), `ParquetExportTests.ExportPreservesDestination` (prior file bytes unchanged) | — |
| PARQUET-09 | Not supported | `Parquet.Encryption.cs`, called from `Parquet.Read.cs` `ReadFooterAsync` | `ParquetReadTests.RejectsEncryptedFooter` (`PARE` magic), `ParquetReadTests.RejectsEncryptedMetadata` (FileMetaData fields 8/9, ColumnChunk fields 8/9; message excludes key bytes), `ParquetReadTests.EncryptionScanKeepsFormatErrors` | Every read, metadata, schema, Bloom and query entry point raises `NotSupportedException` starting `ParquetEncryptionUnsupported:` before any page is decoded. Authenticated AES-GCM decryption with key providers needs a scope decision. |
| PARQUET-10 | Implemented | `ArrowIpc.cs`, `ArrowIpc.Batch.cs`, `ArrowIpc.Export.cs`, `ArrowIpc.Schema.cs` | `ArrowIpcTests.ReadsIndependentStream`, `ArrowIpcTests.RejectsUnsupportedFeatures` (compression) | ArrowIpcWriteTests covers IPC stream and file round trips. [Managed batches](ArrowManagedBatch.md) support IPC stream and file import, shared slices and direct window export. `ArrowManagedExportTests.RoundTripsNonzeroSlice` checks validity, false, empty and nonempty strings, and binary values through both modes. `ChunkBoundary` checks the split at 4,096 rows. |
| PARQUET-11 | Implemented | `ArrowIpc.Dictionary.cs`, `ArrowIpc.File.cs` | `ArrowDictionaryStreamTests.ReadsDictionaryLifecycle`, `RejectsInvalidIndices`, `ArrowDictionaryFileTests.ReadsDictionaryBlocks`, `RejectsMalformedDictionaryBlocks`, `ArrowIpcTests.ReadsDictionaryFixture` | [Dictionary import](ArrowDictionaries.md) supports stream replacements and deltas in both modes. File replacements and invalid indices report the batch. Writers emit plain columns. |
| PARQUET-12 | Implemented | [Leased IPC export](arrow-managed-export.md), `ArrowIpc.Leases.cs`, `ArrowExportBatch.cs` | `ArrowExportBackpressureTests.WaitsForLastRetainedHandle`, `ArrowExportRetentionTests.RetainedStreamOutlivesEnumeration`, `ArrowExportCancellationTests`, `ArrowExportConcurrencyTests`, `ArrowExportPoolFailureTests` | `ArrowExportVariableTests` and `ArrowExportFixedTests` verify exact byte limits. The limit covers the visible IPC message including framing. It excludes pool slack and encoding scratch space. |
| PARQUET-13 | Not supported | — | — | The optional Arrow C Stream bridge is absent and unreachable. |
| PARQUET-14 | Implemented | `samples/Smoke/PortableChecks.cs`, `ParquetCollectionIdChecks.cs`, `WriterChecks.cs` | Both Native AOT targets read and write Parquet and Arrow IPC. `ParquetDecodeAllocationTests` measures rejection of a malformed page expansion. `ArrowAllocationLimitTests` measures rejection of oversized metadata and bodies before payload reads. `ArrowDurableImportTests` and `ParquetDurableImportTests` verify publication and rollback across reopen. | See [Arrow imports](arrow-atomic-import.md) and [Parquet imports](parquet-atomic-import.md). |

## Section contracts

| Section | Status | Evidence | Gap |
| --- | --- | --- | --- |
| 18.2 value mapping | Partial | Read: `ParquetReadTests.IntegerAnnotations`, `ParquetDecimalFixturesTests`, `ParquetTimestampTests.Units`, `ParquetInt96Tests`, `ParquetUuidTests.NetworkOrder`, `ParquetUnknownTests`. Write/read fidelity: `ParquetSchemaFidelityTests.RoundTripsEveryWritableType` covers bool, INT8–INT64, UINT8–UINT64, float and double (NaN, ±infinity, −0), DATE, UTF8, binary with zeros, UUID and nulls under all six codecs. | ParquetWriteTypesTests and ParquetWriteNestedTests cover decimal, timestamp and nested writer round trips; [TIME writing](ParquetTimeWriting.md) includes legacy millisecond and microsecond annotations. No field-ID binding, union-by-name or multi-file scans. |
| 18.2 nested reconstruction | Partial (read) | `ParquetNestedRowsTests.LogicalLists`, `ParquetNestedRowsTests.LogicalMaps`, `ParquetCollectionShapeTests.Lists` | `ParquetWriteNestedTests` checks round trips. [Field-ID projection](parquet-field-identifiers.md) skips unrelated nested leaves. SQL expression projections through repeated elements still require separate evidence. |
| 18.3 pages, encodings, codecs | Implemented (decode) | Uncompressed, Snappy, Gzip, Brotli, Zstandard, LZ4_RAW and legacy LZ4 (`ParquetPages.cs`). Page v1/v2, dictionary, delta, byte-stream-split, ALP. Footer, chunk, row and schema bounds in `Parquet.Read.cs`. Tests: `ParquetPagesTests.RejectsFixtures`, `ParquetCompactTests.Truncated`, `ParquetReadTests.RejectsFraming`, `ParquetReadTests.RejectsMetadata`. | No configurable query memory budget or decompression-ratio limit, and no distinct resource-limit exception. |
| 18.4 scans and pushdown | Partial | `Parquet.Query.cs`, `ParquetPruningTests` | No paths or globs (rejected by design), virtual columns, pushdown diagnostics or toggle. |
| 18.5 metadata SQL | Implemented for streams | `parquet_metadata`, `parquet_schema`, `parquet_file_metadata`, `parquet_kv_metadata` over `'input'`. Tests: `ParquetMetadataQueryTests.QueriesMetadata`, `ParquetSchemaQueryTests`, PARQUET-07 tests. | No payload validation mode. Encrypted files are rejected instead of exposing an encryption-visibility column. |
| 18.6 writing and publication | Partial | `Parquet.Write.cs`, `Parquet.Export.cs`, PARQUET-08 tests, `ParquetWriteTests.Invalid` | `COPY … TO (FORMAT parquet, COMPRESSION …)` writes the types the writer supports (`SqlCopyTests.RoundTripsEveryFormat`); other types fail before output (`SqlCopyTests.RejectsUnsupportedValues`). The managed writer supports [row groups](parquet-row-groups.md), checksums, dictionaries, key-value metadata, [field IDs](parquet-field-identifiers.md) and required fields. Partitioned output and independent page size controls remain open. |
| 18.6 encryption | Not supported | PARQUET-09 | Explicit rejection only. |
| 18.7 Arrow IPC | Partial | Reads include int/uint 8–64, half/float/double, bool, utf8, `LargeBinary`, `LargeUtf8` and `FixedSizeBinary`. Managed batch and slice re-exports, including leased streams, preserve the latter three layouts in streams and files. Ordinary schema-based writes retain their existing type mappings. `ArrowWideOffsetTests`, `ArrowFixedBinaryTests` and `ArrowWideExportTests` cover these paths. [Temporal mappings](ArrowTemporal.md) describe date, time, timestamp and duration reads and writes. `ArrowIpcValidationTests.RejectsFraming`, `ArrowIpcValidationTests.RejectsBuffers`, `ArrowIpcValidationTests.RejectsShortOffsets`, `ArrowIpcTests.ObservesCancellation` | [Dictionary reads](ArrowDictionaries.md) cover stream and file batches. Temporal conversions require exact CLR precision and range. Nested types and compressed IPC remain unsupported. |
| 18.8 C interfaces | Not supported | — | Optional by specification. Absent and unreachable. |

## Counts

- Acceptance IDs: 8 implemented, 4 partial, 2 not supported.
- Section contracts: 2 implemented, 5 partial, 2 not supported.

## Remaining scope

- SQL path, glob and remote binding for `read_parquet` and the metadata functions.
- Authenticated Parquet modular encryption: AES-GCM and AES-GCM-CTR, key providers and interoperability fixtures.
- Arrow nested values, IPC compression and borrowed input buffer contracts.
- Arrow C Stream bridge (PARQUET-13).
