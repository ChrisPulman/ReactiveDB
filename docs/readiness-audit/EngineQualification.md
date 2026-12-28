# Engine qualification evidence

The integration checkout is based on commit `aa3a8cc5`. The runs below used CHRIS-AICS, Windows `10.0.26320` x64, .NET SDK `11.0.101`, and .NET runtimes `10.0.16` and `11.0.1`.

`VerifyTypeFunctionInventory.cs` matched 26 inventory IDs to test fixtures. `VerifyOptionalPackages.cs` ran on .NET 11 and checked the metadata for both library targets.

`ProcessKillCrashTest.cs` passed 40 rounds on .NET 11 with seed 326. It verified 76 published backups and restored databases after the final kill. This test exercises process termination with the operating system still running.

The .NET 10 reader built from `459e58db` opened a compatible checkpoint and rejected an encrypted Format 3 checkpoint, a plaintext checkpoint containing roles (payload V10), and a role journal (payload V9) over the same compatible base checkpoint.

The Release solution build passed with warnings treated as errors for `net10.0` and `net11.0`. On both targets, focused TUnit runs passed the restricted pool, metadata, parallel aggregation, JSON plan, encrypted spill and TLS database link cases. The JSON plan is available through the owner session. The restricted session checks its table grants and denies `EXPLAIN`.

The final aggregate TUnit runs passed all 27,578 tests on each target, with zero failures and zero skips. `VerifyCoverage.cs` verified exactly 100% of lines and branches for every library and the shell. Earlier .NET 11 runs encountered an allocation in `WarmedMembershipDoesNotAllocate` and a denied Windows directory rename in `ExtensionlessOrphanJournalIsRejected`. Both cases passed in isolation and in the final full run after the other verification workloads completed.

The core library covered 62,908 of 62,908 lines and 49,372 of 49,372 branches on .NET 10. It covered 62,703 of 62,703 lines and 49,560 of 49,560 branches on .NET 11. Both packaged consumers passed their managed and Native AOT smoke checks on Windows x64.

`VerifyDocumentedExamples.cs` compiled 176 C# blocks as 145 programs against the local package on each target.

The .NET 11 performance gate compared the integration checkout with `aa3a8cc5`. Its three-round comparison passed the allocation limit for all 22 workloads and the timing limit for 20. The five-round long retest passed timing for the other two. The timing ratios were 1.0592 for `InnerJoin/1024` and 0.9988 for `RangeRead/16384` under the gate's within-mode comparison. The pooled medians for the range read were 8.91 ms and 10.79 ms, respectively.

F1 still requires the merged revision, platform results and recovery artifacts. See [F1](NodeTasks.md#status) and the [open checklist](../ProductionReadiness.md#open-readiness-checklist) for release requirements.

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

The inventory counts above describe the specification-to-test mapping. See the run evidence for executed checks.

TUnit regression tests cover the three previously reported discrepancies.

| ID | Reproduction | Observed | Required |
| --- | --- | --- | --- |
| SQLFRONT-01 | `SELECT 1 /*` | Opening slash at offset 9 | Opening slash at offset 9 |
| TYPES-06 | `DESCRIBE SELECT [1::BIGINT, 1::UBIGINT] AS v` | `HUGEINT[]` | `HUGEINT[]` |
| STRINGS-13 | `SELECT url_decode('%GG')` | Invalid-encoding error | Invalid-encoding error |

See the [open checklist](../ProductionReadiness.md#open-readiness-checklist) and individual inventories for partial cases. No new limits were approved.
