# Asynchronous execution and cancellation

This is the cancellation-boundary reference for every public asynchronous API in `src/ReactiveDB`. It closes [R10](ProductionReadiness.md) ([issue #328](https://github.com/ChrisPulman/ReactiveDB/issues/328)). The acceptance criteria are mapped to tests in [async-execution-evidence.md](async-execution-evidence.md).

Cancellation is cooperative and follows the [.NET cancellation contract](https://learn.microsoft.com/en-us/dotnet/standard/threading/cancellation-in-managed-threads). Pass a token, await completion, and treat `OperationCanceledException` raised before publication as an aborted attempt. Asynchronous enumerables honor both the token passed to the method and the token passed to `GetAsyncEnumerator`/`WithCancellation` unless a row says otherwise.

## Responsiveness contract

R10 required explicit responsiveness criteria. ReactiveDB defines them as follows and the tests in the evidence document verify each one.

1. **Bounded cancellation steps.** Every library-owned loop whose work grows with input size checks cancellation at least once per item, row, page, file, statement or 64 KiB batch. Library-owned comparison sorts stop calling the comparer as soon as cancellation is requested and then throw `OperationCanceledException`.
2. **Bounded caller occupancy.** Library-owned work that grows with data leaves the caller's thread after a bounded prefix:
   - table scans resume on the thread pool after every 1,024 scanned rows; indexed lookup groups do the same after every 1,024 identities;
   - `UPDATE`, `DELETE` and `MERGE` move to the thread pool before the first row when they can visit 1,024 rows or pairs of rows; with a subquery that is evaluated for each row, they move after 32 rows;
   - `INSERT … SELECT` moves after 1,024 input rows, generated series after 1,024 values, and joins without an equality key after 1,024 pairs;
   - the pool can finish the next row before the caller tests for it, and the caller then reads on; mutations with subqueries, series and these joins therefore leave again on the next rows, at most 16 times;
   - ordering, `DISTINCT … ORDER BY` and materialized grouped or windowed results yield to the thread pool before sorting 256 or more items;
   - journal discovery yields every 256 segment names, recovery and staging hashes yield every 64 KiB, and checkpoint or journal payloads larger than 64 KiB yield before DOM parsing;
   - staging and backups yield before serialization once the estimate reaches 256 table headers and rows; foreign-key reconstruction yields every 256 entries;
   - checkpoint pruning releases its lock and yields every 64 deleted segments.
   
   The constants live in [AsyncWork](../src/ReactiveDB/AsyncWork.cs), [JournalRecoveryWork](../src/ReactiveDB/JournalRecoveryWork.cs), [StagingWork](../src/ReactiveDB/StagingWork.cs) and [RelationRecoveryWork](../src/ReactiveDB/RelationRecoveryWork.cs).
3. **No sync-over-async.** The library never blocks on a task (`Wait`, `Result`, `GetAwaiter().GetResult()`). Payload reads and writes use asynchronous stream APIs that receive the token.
4. **Explicit publication boundaries.** Every durable or in-memory publication has a final cancellation check. Cancellation observed before it leaves the previous state unchanged; cancellation requested after it does not undo the commit.

### Outside the contract

These cases are bounded by caller-supplied work or by a single unit and are not interrupted:

- Caller callbacks: `WriteAsync` delegates, row selectors, accumulators, predicates, comparers, JSON converters and synchronous `IEnumerable` inputs run on whichever thread advances the operation. A running callback cannot be interrupted; cancellation is observed at the next library check.
- A single unit: one JSON record or object (`JsonLines`, JSON auto-detection), one Arrow message, one Parquet column chunk after it is buffered, one Parquet row being encoded into memory, one checkpoint page (4 KiB) or hash batch (64 KiB), and one `JsonDocument` parse of a checkpoint or journal payload once started.
- Per-group aggregate finalizers that sort one group's values (`list`, ordered-set, quantile, histogram, LTTB). Cancellation is observed between rows and groups, not inside one group's sort.
- Constant-time filesystem metadata: lease handles, `FileStream` construction, `File.Exists`, `File.Move` and `File.Delete` are synchronous single calls per file.
- In-memory transactions without file I/O. `Database.WriteAsync` runs the callback and `Freeze` on the caller; `Freeze` forks only written tables and costs O(written tables), not O(rows).
- Below-threshold work. Sorts of fewer than 256 items and scans of fewer than 1,024 rows can complete synchronously. Completed awaits continue synchronously and `ConfigureAwait(false)` does not offload preceding work ([guidance](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/async-scenarios)).

The contract establishes boundaries and caller release, not a maximum cancellation latency in wall-clock time. Absolute timings depend on hardware, storage and callbacks; see the performance gates in R20.

## Storage and transactions

| API | Cancellation boundaries | Publication boundary | Tests |
| --- | --- | --- | --- |
| `Database.WriteAsync`, `ExecuteSqlAsync`, `ExecuteReturningAsync` | Before the callback, inside SQL statement execution, and after `Freeze`. | Compare-exchange of the snapshot; cancellation after it does not undo the commit. | [DatabaseTests.Rollback](../tests/ReactiveDB.Tests/DatabaseTests.cs) |
| `Database.WatchAsync`, `DatabaseFile.WatchAsync`, `Table.WatchAsync` | Each iteration; waits use `WaitAsync(token)`. | None (observation). | [TableTests](../tests/ReactiveDB.Tests/TableTests.cs) |
| `DatabaseFile.OpenAsync` | Segment discovery (per name, yield every 256), 64 KiB hash batches, payload parse (yield first above 64 KiB), row codecs, journal replay, relation reconstruction (yield every 256), final check. | None; failure releases the lease and leaves files unchanged. | [JournalReplayCancellationTests](../tests/ReactiveDB.Tests/JournalReplayCancellationTests.cs), [PagedCheckpointCancellationTests](../tests/ReactiveDB.Tests/PagedCheckpointCancellationTests.cs), [StorageCancellationAuditTests.Format3RecoveryCancellationPreservesFiles](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [SqlForeignFileTests](../tests/ReactiveDB.Tests/SqlForeignFileTests.cs), [JournalRecoveryWorkTests](../tests/ReactiveDB.Tests/JournalRecoveryWorkTests.cs) |
| `DatabaseFile.WriteAsync`, `ExecuteSqlAsync`, `ExecuteReturningAsync` | Before staging, after the callback, around serialization (yield at 256 estimated entries), per row codec, per hash batch, and inside the publication lock. | Moving the staged segment; a completed staging write alone is not a commit. | [FileStagingCancellationTests](../tests/ReactiveDB.Tests/FileStagingCancellationTests.cs), [JournalCancellationTests](../tests/ReactiveDB.Tests/JournalCancellationTests.cs), [JournalBoundedCancellationTests](../tests/ReactiveDB.Tests/JournalBoundedCancellationTests.cs) |
| `DatabaseFile.CheckpointAsync`, `CheckpointPagedAsync`, `CheckpointFormat3Async` | Discovery, serialization, row codecs, hash batches, each written page, and before replacement. | Atomic replacement. Pruning after it is not cancellable (see [checkpoint pruning](checkpoint-pruning.md)). | [JournalCancellationTests.CancelledCheckpointPreservesJournal](../tests/ReactiveDB.Tests/JournalCancellationTests.cs), [PagedCheckpointCancellationTests.EncodingCancellationPreservesFiles](../tests/ReactiveDB.Tests/PagedCheckpointCancellationTests.cs), [StorageCancellationAuditTests.Format3EncodingCancellationPreservesFiles](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [CheckpointPruningTests](../tests/ReactiveDB.Tests/CheckpointPruningTests.cs) |
| `DatabaseFile.DisposeAsync` | Not cancellable. Marks the database closed, releases the lease, completes pending watches and awaits extension disposal. A checkpoint still pruning stops at its next batch. | None. | [CheckpointPruningTests](../tests/ReactiveDB.Tests/CheckpointPruningTests.cs) |
| `DatabaseBackup.WriteAsync`, `WriteToStreamAsync` | Before serialization (yield at 256 estimated entries), row codecs, hash batches, before moving the temporary file. | File backups: move. Stream backups may leave partial caller-owned output once writing starts. | [StreamBackupTests](../tests/ReactiveDB.Tests/StreamBackupTests.cs) |
| `DatabaseRestore.RestoreAsync` | Each 4 KiB source read, validation (parse, codecs, relations), before publishing. | Move of the validated temporary file; cancellation leaves no destination or staging file. | [StorageCancellationAuditTests.RestoreCancellationPublishesNothing](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs) |
| `DatabaseIntegrity.CheckAsync` | Same as open, read-only. | None; files are never modified. | [StorageCancellationAuditTests.IntegrityCancellationPreservesFiles](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [DatabaseIntegrityTests](../tests/ReactiveDB.Tests/DatabaseIntegrityTests.cs) |
| `DatabaseCheckpointPages.ReadAsync` | Before reading and on each of at most two page reads. | None. | [StorageCancellationAuditTests.CheckpointPageReadCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs) |
| `TableStorage.SaveAsync`, `LoadAsync` | Row copy per row, serializer stream operations, insertion per row. | Save: atomic replacement. Load: returns nothing on cancellation. | [StorageTests.CancellationPreservesExistingSnapshot](../tests/ReactiveDB.Tests/StorageTests.cs), [StorageCancellationAuditTests.TableLoadCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs) |
| `SqlWriteQueue.ExecuteSqlAsync`, `DisposeAsync` | Admission and pending commands honor each caller's token; a command cancelled before it starts never runs. Disposal is not cancellable and drains accepted work. | The executor's publication boundary. | [SqlWriteQueueTests](../tests/ReactiveDB.Tests/SqlWriteQueueTests.cs) |
| `ExecuteBatchAsync` | Before each statement and inside it. | The single transaction commit; explicit rollback publishes nothing. | [SqlBatchTests](../tests/ReactiveDB.Tests/SqlBatchTests.cs) |

## Tables and SQL queries

| API | Cancellation boundaries | Caller release | Tests |
| --- | --- | --- | --- |
| `Table.ReadAsync`, SQL sequential scans | Before enumeration and each row. | Thread pool after every 1,024 rows. | [SqlActiveScanCancellationTests](../tests/ReactiveDB.Tests/SqlActiveScanCancellationTests.cs), [SqlSortCancellationTests.TableScanLeavesTheCallerAtABatchBoundary](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs), [SqlSortCancellationTests.TableScanObservesCancellationAcrossBatches](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs) |
| `INSERT … SELECT`, `UPDATE`, `DELETE`, `MERGE` | Each input, target and joined row, and once after the move. The statement changes nothing before its last check. | Once, at the bounds above. Index maintenance runs after it. Shorter statements stay on the caller. | [SqlMutationHandoffTests](../tests/ReactiveDB.Tests/SqlMutationHandoffTests.cs) |
| SQL index scans | Entry and each identity. | Thread pool after every 1,024 identities in a group. | [SqlIndexScanTests](../tests/ReactiveDB.Tests/SqlIndexScanTests.cs), [SqlActiveScanCancellationTests](../tests/ReactiveDB.Tests/SqlActiveScanCancellationTests.cs) |
| `ORDER BY`, `DISTINCT … ORDER BY`, grouped `ORDER BY`, ordered window outputs, `OVER (ORDER BY …)` | Each input row; comparisons stop once cancellation is requested. | Thread pool before sorting 256 or more items. | [SqlSortCancellationTests](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs), [GroupedTopNTests](../tests/ReactiveDB.Tests/GroupedTopNTests.cs) |
| Joins (`JOIN`, lateral, positional, `ASOF`) | Build, probe, duplicate expansion and final input completion. | Inherits input scans. | [JoinCancellationTests](../tests/ReactiveDB.Tests/JoinCancellationTests.cs), [SqlPositionalJoinTests](../tests/ReactiveDB.Tests/SqlPositionalJoinTests.cs), [join details](join-cancellation.md) |
| Window functions and `QUALIFY` | Each scanned row, key read, frame row, projection and predicate. | Inherits input scans and sorting. | [WindowCancellationTests](../tests/ReactiveDB.Tests/WindowCancellationTests.cs) |
| Aggregates, `DISTINCT`, set operations | Each input row and each output group. | Inherits input scans. | [GroupedTopNTests](../tests/ReactiveDB.Tests/GroupedTopNTests.cs), [MultisetTests](../tests/ReactiveDB.Tests/MultisetTests.cs) |
| `QuerySql` (snapshot, transaction, `IAsyncEnumerable<T>`), `BoundSqlParameters.Query/ExecuteAsync` | Token reaches every operator above. | As above. | All rows above |
| `QueryMetrics` enumerator | Wraps the inner enumerator and consults the consumer token. | Inherits. | [QueryMetricsTests.CancellationTokens](../tests/ReactiveDB.Tests/QueryMetricsTests.cs) |

## Asynchronous extension operators

All operators check the effective token for every input item, even when the source ignores it, and before each buffered output item.

| API | Tests |
| --- | --- |
| `AggregateBy`, `ScanBy`, `RowNumberBy`, `AggregateBySets`, `Pivot`, `Unnest`, `WhereBetween` | [ExtensionCancellationTests.OperatorStopsAfterCancellation](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs), [UnpivotBindingTests.CancelBetweenColumns](../tests/ReactiveDB.Tests/UnpivotBindingTests.cs) |
| `InnerHashJoin`, `OuterHashJoin`, `SemiJoin`, `AntiJoin`, `LateralJoin`, `PositionalJoin`, `AsOfJoin` | [ExtensionCancellationTests.OperatorStopsAfterCancellation](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs), [SqlPositionalJoinTests](../tests/ReactiveDB.Tests/SqlPositionalJoinTests.cs) |
| `IntersectAll`, `ExceptAll`, `Lag`, `Lead`, `Unpivot` | [MultisetTests](../tests/ReactiveDB.Tests/MultisetTests.cs), [OffsetTests.CancellationIsLinked](../tests/ReactiveDB.Tests/OffsetTests.cs), [UnpivotBindingTests](../tests/ReactiveDB.Tests/UnpivotBindingTests.cs) |
| `ApproxQuantileAsync`, `ReservoirQuantileAsync`, `ApproxTopKAsync`, `ApproxCountDistinctAsync`, `ReduceIntegersAsync` | [ExtensionCancellationTests](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs), [ApproxDistinctTests.CancelDuringRead](../tests/ReactiveDB.Tests/ApproxDistinctTests.cs), [IntegerBatchReductionTests.MidBatchCancellation](../tests/ReactiveDB.Tests/IntegerBatchReductionTests.cs). The reservoir sort is bounded by `sampleSize`. |
| `Table.InsertAsync`, `UpsertAsync`, `DeleteAsync`, `UpdateAsync`, `InsertFromAsync`, `IngestAsync` | [ExtensionCancellationTests](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs), [TableTests](../tests/ReactiveDB.Tests/TableTests.cs), [TableIngestionTests](../tests/ReactiveDB.Tests/TableIngestionTests.cs). Ingestion publishes completed chunks; cancellation does not roll back published chunks. |
| `ObserveQuery`, `ToSignal`, `InsertInto`, `ForEachSignal`, `ExecuteSqlSignal`, `ExecuteReturningSignal` | Subscription disposal or the supplied token cancels the underlying `WatchAsync`, `InsertFromAsync` or SQL execution, which carry the boundaries above. |
| `AsyncServiceLeaseManager`, `StaticExtensionLifecycle`, `StaticExtensionCommandDispatcher` `DisposeAsync` | Not cancellable; they await outstanding leases. See [async service leases](async-service-leases.md). |

## Interchange

| API | Cancellation boundaries | Partial output | Tests |
| --- | --- | --- | --- |
| `Csv.ReadAsync`, `CsvDictionaries.ReadAsync`, `QueryCsvAsync`, `QueryCsvAutoAsync` | Each asynchronous read and each character or record. Inference samples a bounded prefix. | None. | [CsvCancellationTests](../tests/ReactiveDB.Tests/CsvCancellationTests.cs), [CsvReadBoundaryTests](../tests/ReactiveDB.Tests/CsvReadBoundaryTests.cs), [ExtensionCancellationTests.InterchangeQueryObservesCancellationDuringInput](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs) |
| `Csv.WriteAsync`, `CsvDictionaries.WriteAsync` | Each row and field. | Caller-owned writer keeps written rows. | [CsvCancellationTests](../tests/ReactiveDB.Tests/CsvCancellationTests.cs) |
| `JsonLines.ReadAsync`, `WriteAsync`, `QueryJsonObjectsAsync`, `QueryJsonLinesAsync`, `QueryJsonAutoAsync` | Each read segment and record; one record is parsed as a unit bounded by the record limit. | Writer keeps written records. | [JsonLinesTests.EnumerationCancellation](../tests/ReactiveDB.Tests/JsonLinesTests.cs), [JsonAutoQueryTests.EnumerationTokens](../tests/ReactiveDB.Tests/JsonAutoQueryTests.cs), [ExtensionCancellationTests.InterchangeQueryObservesCancellationDuringInput](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs) |
| `QueryBlobReadAsync` | Each read chunk, bounded by `maxBytes`. | None. | [ExtensionCancellationTests.InterchangeQueryObservesCancellationDuringInput](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs) |
| `ArrowIpc.ReadStreamAsync` | Each message read; one message is decoded as a unit. | None. | [ArrowIpcTests.ObservesCancellation](../tests/ReactiveDB.Tests/ArrowIpcTests.cs) |
| `Parquet.ReadAsync`, `QueryParquetAsync` | Footer and column chunk reads, page and value decoding. | None. | [ParquetReadTests.LinkedCancellation](../tests/ReactiveDB.Tests/ParquetReadTests.cs) |
| `Parquet.ReadSchemaAsync`, `ReadFileMetadataAsync`, `ReadKeyValueMetadataAsync`, `ReadColumnMetadataAsync`, `QuerySchemaAsync`, `QueryKeyValueMetadataAsync` | Footer reads (bounded by the footer length) and each metadata row. | None. | Footer reads are shared with `ReadAsync`. |
| `Parquet.ReadBloomFiltersAsync`, `ProbeBloomFiltersAsync`, `QueryBloomProbeAsync` | Footer, each filter read and each probe. | None. | [ParquetBloomProbeTests.ArgumentsAndCancellation](../tests/ReactiveDB.Tests/ParquetBloomProbeTests.cs) |
| `Parquet.WriteAsync` | Each input row and each asynchronous destination write. | Caller-owned stream may hold partial output. | [StorageCancellationAuditTests.ParquetWriteCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs) |
| `Parquet.ExportAsync`, `ExportParquetAsync` | As `WriteAsync`, then before replacement. | None; the temporary file is deleted. | [StorageCancellationAuditTests.ParquetWriteCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [ParquetExportTests](../tests/ReactiveDB.Tests/ParquetExportTests.cs) |

Temporary-file cleanup runs in `finally`; cleanup and filesystem failures can still surface as exceptions. A token cancelled after the final check races with publication, so a cancellation request does not prove that a commit did not occur. Inspect the completed operation and database state. See [file staging details](file-staging-cancellation.md) and [checkpoint cancellation details](checkpoint-cancellation.md).
