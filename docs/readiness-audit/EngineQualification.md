# Engine qualification for draft #809

Windows x64, 27 December 2026, AgentGrid snapshot `fd52306d` with the working-tree changes. The Release solution built with `-warnaserror` and zero warnings. Each full engine run used TUnit with Cobertura coverage. The net10.0 run used six parallel tests, followed by the net11.0 run with four.

| Suite | Target | Passed | Failed | Skipped |
| --- | --- | ---: | ---: | ---: |
| ReactiveDB.Tests | net10.0 | 26,781 | 0 | 0 |
| ReactiveDB.Tests | net11.0 | 26,781 | 0 | 0 |
| ReactiveDB.UI.Tests | net10.0 | 3,637 | 0 | 0 |
| ReactiveDB.UI.Tests | net11.0 | 3,637 | 0 | 0 |

The previously reported scope, capture-label, vector plan, pivot recovery, imported-check and HUGEINT reduction failures did not recur. The Windows cleanup tests exercise access denied, sharing violation and directory-not-empty errors, including persistent failures. The transfer tests check large escaped path lists and redaction when nested matching fails. No original timeout stack was available to identify a single failing expression.

Both packaged Native AOT runs passed with the local ReactiveDB package `0.0.0-alpha.0.806` on Windows x64, including the SQLite generated-column smoke case. Performance comparisons, other operating systems and the release CI matrix were not rerun.

## Coverage

The unmodified `scripts/VerifyCoverage.cs` stops on `DatabaseLinkClient.Reactive.cs` line 68 on both targets. The combined gate is open. The table reports covered/total counts from the original class-level Cobertura records, including all misses. Each package was also checked separately with the same `CoverageGate.Verify` logic. The engine subtotal groups files by ownership for review. No report or instrumentation was filtered for the gate.

| Assembly or file group | net10.0 lines | net10.0 branches | net11.0 lines | net11.0 branches |
| --- | ---: | ---: | ---: | ---: |
| **ReactiveDB, entire assembly** | 60420/60448 | 47777/47800 | 60217/60247 | 47967/47994 |
| Engine files outside the two groups below | 59570/59570 | 47426/47426 | 59390/59390 | 47592/47592 |
| Database links and WebSockets | 818/846 | 336/356 | 795/825 | 360/384 |
| StorageBarrier.cs (mobile platform selection) | 32/32 | 15/18 | 32/32 | 15/18 |
| ReactiveDB.Shell | 931/931 | 630/630 | 920/920 | 634/634 |
| ReactiveDB.Avro | 1540/1540 | 1040/1040 | 1532/1532 | 1044/1044 |
| ReactiveDB.Browser | 27/39 | 2/4 | 26/35 | 2/4 |
| ReactiveDB.DeltaLake | 1063/1063 | 808/808 | 1052/1052 | 816/816 |
| ReactiveDB.Excel | 1178/1178 | 898/898 | 1164/1164 | 904/904 |
| ReactiveDB.Http | 553/553 | 348/348 | 550/550 | 352/352 |
| ReactiveDB.Iceberg | 1162/1162 | 1075/1075 | 1157/1157 | 1077/1077 |
| ReactiveDB.MySql | 55/55 | 10/10 | 55/55 | 10/10 |
| ReactiveDB.Orc | 1776/1776 | 1068/1068 | 1769/1769 | 1072/1072 |
| ReactiveDB.Paged | 316/317 | 145/150 | 312/313 | 150/156 |
| ReactiveDB.PostgreSql | 45/45 | 4/4 | 45/45 | 4/4 |
| ReactiveDB.RecoveryProbe | 40/40 | 10/10 | 40/40 | 10/10 |
| ReactiveDB.Relational | 721/721 | 305/305 | 704/704 | 317/317 |
| ReactiveDB.Sqlite | 255/255 | 56/56 | 253/253 | 58/58 |
| ReactiveDB.SqlServer | 137/137 | 4/4 | 137/137 | 4/4 |
| ReactiveDB.Sync | 431/486 | 148/180 | 440/495 | 153/186 |

## Remaining misses by file

Each entry gives the source line number. **L** marks a missed line and **B** gives the number of missed branches. Repeated numbers denote separate class records on the same source line. The three branches in `StorageBarrier.cs` select Apple mobile and Android platform families. This report groups them with M9 because the platform expansion added those checks. The file was left unchanged. The generated SyncJson files come from the Sync project.

| File | net10.0 | net11.0 |
| --- | --- | --- |
| BrowserDatabase.cs | 82L | None |
| ColumnPage.cs | 171B1, 173L | 171B1, 173L |
| DatabaseLinkClient.Reactive.cs | 68L, 130L, 133L, 134L, 136L, 139B1, 184B1, 241B1, 243L, 284L, 286L, 287LB2, 388L, 394L | 68L, 124B1, 130L, 133L, 134L, 136L, 139B1, 184B1, 241B1, 243L, 286L, 287LB2, 288L, 384B1, 388L, 394L |
| DatabaseLinkServer.cs | 245L, 260L, 455LB2 | 245L, 455LB2 |
| DatabaseLinkServer.WebSocket.cs | 53L | 53L |
| DatabaseLinkSession.cs | 28L, 229B1, 258B1, 299LB2, 301L | 28L, 229B1, 258B1, 259L, 299LB2, 301L, 317B1 |
| DatabaseLinkSubscriptionManager.cs | 107B1, 124B1, 126L | 107B1, 120B1, 124B1, 126L |
| DatabaseLinkWebSocketStream.cs | 54B1, 56L, 96L | 54B1, 56L, 89L, 91L, 96L |
| IndexedDbCheckpointStore.cs | 19L, 20L, 21L, 26L, 27L, 28L, 29LB2, 30L, 35L, 36L, 37L | 19L, 20L, 26L, 27L, 28L, 29LB2, 35L, 36L, 37L |
| PagedDatabase.cs | 93B1, 171B1 | 93B1, 171B1, 217B1 |
| PagedSnapshot.cs | 85B1, 148B1 | 85B1, 148B1 |
| ReconnectingDatabaseLink.cs | 129B1, 163B1, 165L, 168B1, 201L, 231L, 233L, 257L, 266B1, 268L, 343B1, 345L, 367B1 | 129B1, 163B1, 165L, 168B1, 201L, 231L, 233L, 257L, 266B1, 268L, 343B1, 345L, 367B1 |
| StorageBarrier.cs | 24B3 | 24B3 |
| SyncJson.Boolean.g.cs | 22LB2 | 22LB2 |
| SyncJson.g.cs | 32L, 34L, 44B1, 46L, 47L, 56B1, 58L, 59LB4, 61L, 70LB4, 72L, 75LB2, 77L, 78LB4, 80L, 84L | 32L, 34L, 44B1, 46L, 47L, 56B1, 58L, 59LB4, 61L, 70LB4, 72L, 75LB2, 77L, 78LB4, 80L, 84L |
| SyncJson.GetJsonTypeInfo.g.cs | 16L, 17L, 50B1, 54L | 16L, 17L, 50B1, 54L |
| SyncJson.Guid.g.cs | 22LB2 | 22LB2 |
| SyncJson.Int64.g.cs | 22LB2 | 22LB2 |
| SyncJson.String.g.cs | 22LB2 | 22LB2 |
| SyncJson.SyncChange.g.cs | 35L, 58L, 59L, 66L, 78L, 79L, 86L, 98L, 99L, 106L, 118L, 119L, 126L, 140L, 141L, 148L, 160L, 161L, 168L, 180L, 188L, 201B1, 203L, 204L | 35L, 60L, 61L, 68L, 80L, 81L, 88L, 100L, 101L, 108L, 120L, 121L, 128L, 142L, 143L, 150L, 162L, 163L, 170L, 182L, 190L, 203B1, 205L, 206L |
| SyncJson.SyncChangeArray.g.cs | 47B1, 49L, 50L | 49B1, 51L, 52L |
| SyncJson.SyncReplica.g.cs | 22LB2, 35L, 58L, 59L, 66L, 78B1, 80L, 81L | 22LB2, 35L, 60L, 61L, 68L, 80B1, 82L, 83L |
| SyncJson.SyncReplicaArray.g.cs | 47B1, 49L, 50L | 49B1, 51L, 52L |
| SyncStore.cs | 88B1 | 88B1, 233B1 |
