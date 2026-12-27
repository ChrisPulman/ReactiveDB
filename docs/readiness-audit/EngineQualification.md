# Engine qualification for [PR #809](https://github.com/ChrisPulman/ReactiveDB/pull/809)

The coordinator supplied these results for the exact engine change on 27 December 2026. They supersede the earlier mixed-worktree totals. F1 must qualify the merged release separately.

| ReactiveDB.Tests | Passed | Lines | Branches |
| --- | ---: | ---: | ---: |
| net10.0 | 26,717 | 100% | 100% |
| net11.0 | 26,717 | 100% | 100% |

[VerifyCoverage.cs](../../scripts/VerifyCoverage.cs) passed on both targets. All documented C# examples compiled. All 22 [performance cases](../end-to-end-benchmarks.md#ci-performance-gate) passed the time and allocation limits after the cost in the six flagged cases was removed and the gate rerun. [Spill measurements](R18-qualification.md) show the accepted cost of enforcing the memory limit for joins and keyed recursion.

Earlier Windows x64 checks passed both packaged Native AOT consumers with `0.0.0-alpha.0.806` and all 11 portable fault drills with reopen checks across three checkpoint formats. Those results do not qualify the merged packages or other operating systems.

The 12 PR CI lanes are running. [F1](NodeTasks.md#status) needs the merged revision, all platform results and recovery artifacts. The [open checklist](../ProductionReadiness.md#open-readiness-checklist) distinguishes unverified behavior from D4 and the optional Arrow C stream.

## R1 evidence check

The review found 266 acceptance IDs in chapters 05–23, including DDL-12a and DDL-12b. Of these, 263 cite at least one test, including partial evidence. PARQUET-13 is excluded by D2. HOST-03 now has a [pooled return witness](../../tests/ReactiveDB.Tests/PooledDatabaseConnectionTests.cs) and a [session reset inventory](../connection-pooling.md). SEC-06 was a gap in this review and now has [tests and documented limits](../EncryptedStorage.md). D4 limits writes to one database per transaction.

| Chapter | IDs | Chapter | IDs | Chapter | IDs |
| --- | ---: | --- | ---: | --- | ---: |
| 05 | 17 | 12 | 18 | 19 | 14 |
| 06 | 17 | 13 | 16 | 20 | 12 |
| 07 | 16 | 14 | 21 | 21 | 6 |
| 08 | 15 | 15 | 10 | 22 | 6 |
| 09 | 12 | 16 | 17 | 23 | 6 |
| 10 | 16 | 17 | 14 | | |
| 11 | 17 | 18 | 16 | | |

The local Release build passed with warnings treated as errors. On each target, 78 SQL conformance tests, 7 new acceptance tests and 179 type and function tests passed. [VerifyTypeFunctionInventory.cs](../../scripts/VerifyTypeFunctionInventory.cs) verified 26 R15 fixture IDs on each target. These focused checks are separate from the full PR run.

TUnit regression tests cover the three previously reported discrepancies.

| ID | Reproduction | Observed | Required |
| --- | --- | --- | --- |
| SQLFRONT-01 | `SELECT 1 /*` | Opening slash at offset 9 | Opening slash at offset 9 |
| TYPES-06 | `DESCRIBE SELECT [1::BIGINT, 1::UBIGINT] AS v` | `HUGEINT[]` | `HUGEINT[]` |
| STRINGS-13 | `SELECT url_decode('%GG')` | Invalid-encoding error | Invalid-encoding error |

See the [open checklist](../ProductionReadiness.md#open-readiness-checklist) and individual inventories for partial cases. No new limits were approved.
