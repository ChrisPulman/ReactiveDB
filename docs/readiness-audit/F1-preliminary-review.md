# F1 preliminary review of R01–R24

Review date: 28 December 2026. It covers `main` together with pull requests #813, #814 and #815 and the corrections listed below. It ran on Windows 11 x64 with .NET SDK 11.0.101 and runtimes 10.0.16 and 11.0.1. It does not replace the final review of [F1](NodeTasks.md#status) on one merged revision, and it does not close an issue.

"Met" means that an implementation and a test that asserts the behavior exist, and that an attempt to refute the claim failed or its defect was corrected. "Partly" means that at least one criterion still has a known gap.

## Results

| Requirement | Result | Evidence | What is missing |
| --- | --- | --- | --- |
| R01 Restore | Met | `BackupRestoreTests`, `DatabaseFileOverlapTests` | – |
| R02 Contention | Met | `ConcurrentFileDrillTests`, `SerialTransactionTests` | – |
| R03 Process termination | Met on Windows | `ProcessRecoveryTests`, 58 forced terminations with 50 online backups | Linux and macOS lanes on the merged revision |
| R04 Coverage gate | Met | `VerifyCoverage.cs`, `TestCoverageGate.cs` | – |
| R05 Package consumer | Met on Windows x64 | `TestPackageConsumer.cs` | Other platforms |
| R06 Storage failures | Met | `StorageFailureTests`, `CheckpointBoundaryTests`, `LeftoverFilesTests` | – |
| R07 Power loss | Partly | [Virtual machine experiment](../power-loss-experiment.md) for revision `39ad80cd` | Repeat it for the merged storage code, encrypted files, key rotation and `ReactiveDB.Paged` |
| R08 Versioning and upgrade | Met | `ReleasedPackageFixtureTests`, `ReleasedCatalogFixtureTests`, `ZoneReleaseRecoveryTests`, rollback drill for alpha.1 to alpha.5 | – |
| R09 Invariants | Met | `SerialTransactionTests` | – |
| R10 Asynchronous execution | Met | `StorageCancellationAuditTests`, `SqlMutationHandoffTests` | – |
| R11 Reactive streams | Met | `ReactiveContractTests`, `BoundedDeliveryTests` | – |
| R12 Platforms | Partly | [Verify workflow](../../.github/workflows/verify.yml) | All 12 lanes green on one merged revision; the iOS host check of the extended platforms workflow |
| R13 Public API | Reviewed | [Package matrix and member review](../api-review.md), `VerifyApiReview.cs`, `CheckApi.cs` | HOST-06 remains partial |
| R14 SQL | Met | [SQL inventory](../SqlConformance.md) | Tasks 5, 7 and 13 covered by the regression tests below |
| R15 Types and functions | Partly | [Type inventory](../TypeFunctionConformanceInventory.md), `DoubleIdentityTests`, `DeclaredExpressionTypesTests` | Tasks 2, 4, 8 and 14 below are done. The final review on the merged revision and the [remaining release evidence](../TypeFunctionConformanceInventory.md#remaining-release-evidence) are open. |
| R16 Paged storage | Met | `RDBRX003`: met. `PagedDatabaseTests`, `PagedRecoveryTests`, `PagedFileTests` | – |
| R17 Optimization | Met | `OptimizerEquivalenceCorpusTests` | – |
| R18 Vectorized execution | Met on Windows | [R18 qualification](R18-qualification.md), 358 random queries in 9 configurations without a difference | Platform lanes and the performance comparison on the merged revision |
| R19 Interchange | Partly | [Interchange inventory](../InterchangeInventory.md) | Tasks 10, 11 and 12 below are done. The inventory lists the remaining limits |
| R20 Performance gate | Met | `TestPerformanceGate.cs` | Fresh comparison on the merged revision |
| R21 Sustained load | Met for its measured envelope | [Capacity](../capacity-soak.md) | Repeat for the merged revision |
| R22 Security and malformed input | Partly | [Security review](../security-review.md), `MalformedInputFuzzTests`, `ReaderMutationTests`, `TextEncodingErrorTests` | Tasks 10 and 11 below are done. Repeat for the merged revision |
| R23 Signed release | Met by the rehearsal | [Installed release package](../installed-release-package.md) | Repeat for the release candidate |
| R24 Operations | Met on Windows | [Operations](../operations.md) | Platform drills on the merged revision |

Security targets SEC-01 to SEC-06 and host contracts HOST-02 to HOST-05 are met on Windows. SEC-04 is met since task 11. [Task 9 host checks](../api-review.md#host-acceptance) passed HOST-01 on both Windows x64 Native AOT targets. HOST-06 passed simulated association and transport tests but still lacks an isolated desktop shell round-trip.

## Corrected in this review

| Area | Before |
| --- | --- |
| Checkpoint | A checkpoint after an unconfirmed commit could publish that commit. It now requires a reopen. |
| Links | A symbolic link gave one database two locks and two journals. |
| Backup | A backup could be written beside an existing journal, which then belonged to another database. |
| Transactions | A read-only transaction published a new version when it committed. |
| Roles | An owner `REVOKE` left grants of other grantors in place. Privileges on quoted names could not be granted. Restricted sessions could read the text of views. |
| Views | A view returned the values of another column after a schema change of its source. It now reports the change until it is replaced. |
| Dependencies | A foreign key to another schema blocked unrelated `DROP` statements. |
| Text conversion | `concat` and other implicit conversions of dates and boolean values depended on the .NET format, not on the SQL format. |
| Functions | `date_diff('week')`, `split_part` with position 0, ISO week 53 in a year with 52 weeks, and `MEDIAN` of large `DOUBLE` values |
| Export | Views could be written before their sources. Macros, full-text indexes and foreign-key cycles were omitted without an error. They are now exported (task 12). Imported sequence values were not validated. |
| File access | Errors contained local paths. A path could name an alternate data stream on Windows. |
| Malformed files | An Avro schema with invalid Unicode and a Parquet dictionary with an invalid width gave the wrong error type. Tasks 10 and 11 corrected Avro text, workbook cells and ranges, JSON surrogates and CSV encoding. |

## Review tasks and outcomes

The order is the order of importance. Tasks marked "done" were completed after this review; their third column names the evidence.

| Task | Scope | Accepted when |
| --- | --- | --- |
| 1. Time zone release (R08) | Done. A file of another IANA release opens. Stored instants stay, and generated values, keys and indexes are rebuilt with the embedded rules. See [files of another release](../ZoneMetadata.md#files-of-another-release), also for the two cases that are refused with an instruction. | `ZoneReleaseRecoveryTests` opens pinned files of release 2024b. |
| 2. `DOUBLE` equality (R15) — done | Comparison, hashing and grouping converted through `decimal`. .NET 10 kept 15 digits, so `DELETE FROM d WHERE v = 0.3` also deleted `0.1 + 0.2`. This review called .NET 11 correct, but it was not: `v = 0.3` found no row there. Every finite `DOUBLE` now has one [exact number](../NumericKeys.md) on both targets, for scans, vectors, joins, groups, `DISTINCT`, sums, extrema and keys. Indexes are built from the stored values, so earlier files need no change. Fractional DOUBLE text now shares the shortest digits used by numeric keys. DECIMAL casts round once at the requested scale. The runtime formatter on .NET 10.0.13 and 10.0.14 writes 2<sup>-25</sup> and 2<sup>-958</sup> with the digits of a neighbor, and .NET 10 converts some long decimals to the wrong neighbor, so that a written value was not found by its own literal. | `SqlDoubleDecimalReferenceTests` checks text round trips and fixed-point casts across all binary exponents and SQL scales. Both targets give the same rows for adjacent `DOUBLE` values: `DoubleIdentityTests` and `SqlRealNumberTests` compare random neighbors with unbounded arithmetic, and `EarlierFileGivesExactRows` opens a file of the earlier version. `LiteralsFindTheirOwnValue` stores, finds and deletes values by their literals. The performance comparison with `b298ca09d` (short mode, 16 processes for each revision, .NET 10.0.16, Windows x64, Core i7-1260P) passed all 22 cases in the first measurement: time ratios from 0.70 to 1.07 with a limit of 1.15, and at most 1.0% more allocation with a limit of 10%. |
| 3. `ReactiveDB.Paged` recovery (R16) | Done. A commit records its confirmation in the other slot, and slots and pages have a store identity. See [recovery](../PagedDatabase.md#recovery), also for the limits of files that earlier versions wrote. | `PagedRecoveryTests` cuts a commit at every sector of each write, damages each field and opens files that an earlier version wrote. |
| 4. Declared types in `CREATE TABLE AS` (R15) — done | `greatest(p, 1.5)` over an empty table declared `INTEGER`, and a later insert of 2.7 stored 3. [Column types](../structural-ctas.md) now come from the expression. | `DeclaredExpressionTypesTests`: 586 expressions have one type for empty and filled tables. `UntypedExpressionsAskForCast` checks that the others fail and ask for a `CAST`. |
| 5. Schema changes (R14, DDL-10) | `DROP COLUMN` checks views before publication. Default and explicit `RESTRICT` reject dependencies. `CASCADE` removes the affected view chain. | `SqlViewSourceTests` checks unchanged snapshots, wildcard and predicate dependencies and surviving views. |
| 6. Long statements (R10) | Done. `INSERT … SELECT`, `UPDATE`, `DELETE` and `MERGE` move to the thread pool within the bound in [asynchronous execution](../async-execution.md). | `SqlMutationHandoffTests` counts the rows on the calling thread and tests cancellation and atomicity. |
| 7. Correlated queries (R14) | Grouped projection and HAVING, correlated CTEs, final ordering expressions and window calls in QUALIFY. | `GroupedCorrelationTests` and `WindowClauseExpressionsTests` include seeded reference comparisons. |
| 8. Text and numeric gaps (R15) — done | Regular expressions split characters outside the basic plane. `sum` and `avg` failed at the ends of their range, and `median` failed for 38-digit decimals. Map lookup did not convert its key. | `SupplementaryCharacterTests`, `NumericRangeEndTests` and `MapKeyConversionTests` have success and error tests for each. |
| 9. API review (R13) | [Reviewed](../api-review.md) 179 core and 66 optional types on each target. The Ubuntu quick job checks missing and stale rows. | All 11 available alpha.5 baselines passed. Four packages had no alpha.5 release. |
| 10. Malformed text (R19, R22) | Done. A lone surrogate in JSON raises `JsonException`, or `FormatException` in SQL functions. Invalid UTF-8 in CSV raises `FormatException`. The message has the position and no local path. `TextEncodingErrorTests`. | Each reader raises its documented format error. |
| 11. Mutation tests (SEC-04) | Done. `ReaderMutationTests` covers Avro, ORC, XLSX and the SQL file readers with limits for time and allocation. The defects it found are F7 to F10 in the [security review](../security-review.md#findings), with retained inputs in `ReaderMutationRegressionTests`. | Seeded cases with time and allocation limits exist for each reader. |
| 12. Export coverage (R19) | Done. Macros, full-text indexes and foreign-key cycles are written with manifest version 5. Older exports still import. `SqlExportObjectTests`. | They survive an export and import. |
| 13. Temporary tables (R14, DDL-03) | [Session scope](../Schemas.md) applies to temporary tables, views and macros. Direct calls share the handle’s implicit session. | `ConnectionTemporaryTests`, `SqlRoleTemporarySessionTests`, `PooledSessionStateTests` and desktop listing tests cover isolation and lifetime. |
| 14. Catalog names (R15) — done | [`hash()`](../ValueHash.md), [`era`](../LargeCalendar.md), JSON [`->` and `->>`](../json-extraction-composition.md), and [`to_json`](../json-write.md) for several types were missing. | Each name works: `ValueHashTests`, `EraTests`, `JsonArrowTests` and `JsonValueTests`. |
| 15. Memory budget (R18) | [Query limits](../BufferLimits.md#retained-aggregate-inputs-and-membership-sets) cover retained global reduction inputs and IN sets. | `SqlRetainedInputTests` and `SqlMembershipMemoryTests` check reservation, failure and release. |
| 16. Leftover files (R06) | Done. An open removes `.tmp` files with an exact generated name of the database when no process uses them. See [durability](../durability.md#limits-of-recovery). | `LeftoverFilesTests` |

## Results of the checks

| Check | Result |
| --- | --- |
| Release build of `ReactiveDB.slnx` with `-warnaserror` | 0 warnings, 0 errors |
| Library suite, .NET 10 | 27,667 tests, 27,666 passed. `PreparedSchemaChangeTests.RemovedColumnIsAnError` expected the wrong exception type; the test was corrected and passed when it ran again. |
| Library suite, .NET 11 | 27,667 tests, 27,666 passed, with the same test corrected in the same way |
| Coverage, .NET 10 | Exactly 100%. Core library: 62,969 lines and 49,450 branches |
| Coverage, .NET 11 | Exactly 100%. Core library: 62,763 lines and 49,638 branches |
| Rollback drill for alpha.1 to alpha.5 | Passed on both targets |
| Packaged consumer, managed and Native AOT, Windows x64 | Passed on both targets |
| Public API against alpha.5 | No breaks reported for the core and ten released optional packages on either target. Browser, Http, Paged and Sync have no matching baseline. |

The performance comparison and the forced-termination script were not repeated on the corrected code.
