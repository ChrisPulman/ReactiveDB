# R10 asynchronous execution evidence

This record maps each [R10](https://github.com/ChrisPulman/ReactiveDB/issues/328) acceptance criterion to the implementation and the deterministic TUnit tests that verify it. The per-API boundary reference is [async-execution.md](async-execution.md).

## Criterion 1: cancellation during scans, writes, recovery and checkpointing

| Area | What is cancelled | Tests |
| --- | --- | --- |
| Scans | Sequential and indexed SQL scans after rows were yielded, with either token. | [SqlActiveScanCancellationTests.CancelsAfterPrefix](../tests/ReactiveDB.Tests/SqlActiveScanCancellationTests.cs) |
| Scans | A rejecting filter across scan batches, so no row reaches the consumer. | [SqlSortCancellationTests.TableScanObservesCancellationAcrossBatches](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs) |
| Scans | Comparison sorts for `ORDER BY`, `DISTINCT … ORDER BY`, grouped ordering, ordered window output and `OVER (ORDER BY …)`, below and above the yield threshold. The comparer is never called after cancellation. | [SqlSortCancellationTests.SortStopsComparingAfterCancellation](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs), [SqlSortCancellationTests.ArraySortObservesCancellation](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs) |
| Scans | Joins, windows, `QUALIFY`, grouped top-N. | [JoinCancellationTests](../tests/ReactiveDB.Tests/JoinCancellationTests.cs), [WindowCancellationTests](../tests/ReactiveDB.Tests/WindowCancellationTests.cs), [GroupedTopNTests](../tests/ReactiveDB.Tests/GroupedTopNTests.cs) |
| Scans | Fourteen asynchronous extension operators whose source ignores the token. | [ExtensionCancellationTests.OperatorStopsAfterCancellation](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs) |
| Scans | CSV, JSON object and blob queries after the first input read. | [ExtensionCancellationTests.InterchangeQueryObservesCancellationDuringInput](../tests/ReactiveDB.Tests/ExtensionCancellationTests.cs) |
| Writes | File staging, publication lock and hash batches; completed staging is not publication. | [FileStagingCancellationTests](../tests/ReactiveDB.Tests/FileStagingCancellationTests.cs), [JournalCancellationTests.CancelledWritePreservesExistingJournal](../tests/ReactiveDB.Tests/JournalCancellationTests.cs), [JournalRecoveryWorkTests.CancellationDuringStagingHashSkipsFile](../tests/ReactiveDB.Tests/JournalRecoveryWorkTests.cs), [JournalBoundedCancellationTests](../tests/ReactiveDB.Tests/JournalBoundedCancellationTests.cs) |
| Writes | Backups, restore transfer and validation, table snapshots, Parquet stream writes and atomic export. | [StreamBackupTests](../tests/ReactiveDB.Tests/StreamBackupTests.cs), [StorageCancellationAuditTests.RestoreCancellationPublishesNothing](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [StorageTests.CancellationPreservesExistingSnapshot](../tests/ReactiveDB.Tests/StorageTests.cs), [StorageCancellationAuditTests.ParquetWriteCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs) |
| Recovery | Legacy, paged and generation 3 images during decoding and journal replay; the lease is released and all bytes are unchanged. | [JournalReplayCancellationTests](../tests/ReactiveDB.Tests/JournalReplayCancellationTests.cs), [PagedCheckpointCancellationTests.RecoveryCancellationPreservesFiles](../tests/ReactiveDB.Tests/PagedCheckpointCancellationTests.cs), [StorageCancellationAuditTests.Format3RecoveryCancellationPreservesFiles](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [TableCheckpointCancellationTests](../tests/ReactiveDB.Tests/TableCheckpointCancellationTests.cs) |
| Recovery | Foreign-key reconstruction, integrity checks, page reads, table loads, discovery, hashing and parsing. | [SqlForeignFileTests.CancelledRelationRecoveryReleasesLeaseAndCanRetry](../tests/ReactiveDB.Tests/SqlForeignFileTests.cs), [StorageCancellationAuditTests.IntegrityCancellationPreservesFiles](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [StorageCancellationAuditTests.CheckpointPageReadCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [StorageCancellationAuditTests.TableLoadCancellationIsObserved](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [JournalRecoveryWorkTests](../tests/ReactiveDB.Tests/JournalRecoveryWorkTests.cs) |
| Checkpointing | Legacy, paged and generation 3 encoding; the previous image and journal survive and no staging file remains. | [JournalCancellationTests.CancelledCheckpointPreservesJournal](../tests/ReactiveDB.Tests/JournalCancellationTests.cs), [PagedCheckpointCancellationTests.EncodingCancellationPreservesFiles](../tests/ReactiveDB.Tests/PagedCheckpointCancellationTests.cs), [StorageCancellationAuditTests.Format3EncodingCancellationPreservesFiles](../tests/ReactiveDB.Tests/StorageCancellationAuditTests.cs), [CheckpointPruningTests](../tests/ReactiveDB.Tests/CheckpointPruningTests.cs) |

## Criterion 2: documented boundaries and no blocking of callers on long-running work

| Requirement | Implementation | Tests |
| --- | --- | --- |
| Every public asynchronous API has a documented boundary. | [async-execution.md](async-execution.md) tables cover storage, transactions, SQL, extension operators and interchange APIs. | Each table row links its tests. |
| Table scans release the caller after a bounded prefix. | [Table snapshot scan](../src/ReactiveDB/Table.cs) and [indexed group scan](../src/ReactiveDB/SqlIndexScan.cs) yield to the thread pool every [`AsyncWork.ScanBatch`](../src/ReactiveDB/AsyncWork.cs) rows. | [SqlSortCancellationTests.TableScanLeavesTheCallerAtABatchBoundary](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs) starts a query on a dedicated thread and verifies that the scan leaves it at a batch boundary and never returns. If the pool resumes the scan before the caller awaits the pending row, the caller continues synchronously until the next boundary, which is normal asynchronous completion. |
| Long mutations release the caller after a bounded prefix. | [`AsyncWork.BeforeScan` and `AsyncWork.Visit`](../src/ReactiveDB/AsyncWork.cs) queue the remaining statement to the thread pool. | [SqlMutationHandoffTests](../tests/ReactiveDB.Tests/SqlMutationHandoffTests.cs) counts the rows that run on a dedicated caller thread, cancels statements before and after the move, and compares the snapshot. |
| Large sorts never run on the caller. | [`AsyncWork.SortAsync`](../src/ReactiveDB/AsyncWork.cs) yields before sorting 256 or more items. | [SqlSortCancellationTests.LargeSortsLeaveTheCaller](../tests/ReactiveDB.Tests/SqlSortCancellationTests.cs) verifies every comparison of a 300-row sort runs on the thread pool and an 8-row sort stays inline. |
| Large payload parsing does not run on the caller. | [`JournalRecoveryWork.ParseAsync`](../src/ReactiveDB/JournalRecoveryWork.cs) yields before parsing payloads above 64 KiB. | [JournalRecoveryWorkTests.LargePayloadYieldsThenParses](../tests/ReactiveDB.Tests/JournalRecoveryWorkTests.cs), [Format3CheckpointTests](../tests/ReactiveDB.Tests/Format3CheckpointTests.cs) |
| Staging, backup, recovery and pruning yield. | Existing batching from #388, #451–#453, #489, #491, #547, #559 and #576. | [JournalRecoveryWorkTests.DiscoveryOrdersAllBatches](../tests/ReactiveDB.Tests/JournalRecoveryWorkTests.cs), [StreamBackupTests](../tests/ReactiveDB.Tests/StreamBackupTests.cs), [CheckpointPruningTests](../tests/ReactiveDB.Tests/CheckpointPruningTests.cs) |
| No sync-over-async. | Audit of `src/ReactiveDB` found no `Wait()`, task `Result` or `GetAwaiter().GetResult()`; `CA1849` is enforced as an error. | Release build with `-warnaserror`. |

## Gaps fixed in the audit

- Comparison sorts for `ORDER BY`, `DISTINCT … ORDER BY`, grouped results, window output order and window partition order ran without cancellation; they now use [`AsyncWork.Sort`](../src/ReactiveDB/AsyncWork.cs).
- Table and indexed scans never yielded, so a long filter or sort ran entirely on the caller.
- Checkpoint and journal payloads were parsed synchronously on the caller regardless of size.
- `AggregateBy` and `ScanBy` relied on the source to honor the token; a source that ignored it ran to completion or never cancelled.
- Paged checkpoint writing now checks cancellation per page, and batch scripts check before each statement.

## Verification

Run the gates from [Verification.md](Verification.md). Results for the reviewed revision are recorded in the pull request that removed R10 from [ProductionReadiness.md](ProductionReadiness.md).
