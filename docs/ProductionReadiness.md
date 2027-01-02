# Production readiness

ReactiveDB 0.1.0-beta.1 is a prerelease for evaluation, not a stable production release. Passing coverage alone does not establish correctness, durability or operational suitability. The tables below preserve the readiness work and its historical evidence. See the [security review](security-review.md) and [platform support matrix](ExtendedPlatforms.md) for the scope and known limits.

The readiness checklist records the work and checks tracked before beta release. Use separate worktrees and agents for independent tasks. Group related changes into larger PRs so they share a CI run. Remove a task only when its acceptance conditions pass for the reviewed implementation and its PR records the evidence. Preserve task identifiers in PR descriptions and commit messages so Git history supplies the completion record. Do not renumber remaining tasks. Split a large task into individually testable follow-up tasks before implementation and retain its original scope until all follow-ups are verified.

## Reactive links workstream

The [M8 workstream](#m8-reactive-database-links) added five issues to the earlier release inventory. Both ordinary requests and opt-in reactive sessions use **protocol V1**.

## Status on 29 December 2026

[PR #809](https://github.com/ChrisPulman/ReactiveDB/pull/809) contains the S1–S13, T1–T5, V1–V8 and X1–X14 implementation work. [Engine qualification](readiness-audit/EngineQualification.md) records its results. The [preliminary review of R01–R24](readiness-audit/F1-preliminary-review.md) covers that work and pull requests #813, #814 and #815. Its 16 tasks are done.

[Verify run 52507338115](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52507338115) passed all 12 platform lanes, the performance comparison on three systems and the three live database jobs. It tested the exact source tree of commit `6da1fa54` on `main`. The [extended platform run](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52591805371) passed 18 jobs on the merged commit. Hardware and three optional jobs were skipped. On 31 December 2026 [Verify run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343) passed the same jobs on PR head `b67380536`, merged with a browser runner change as `ff7e091d` ([#825](https://github.com/ChrisPulman/ReactiveDB/pull/825)): 29,557 library tests and 3,894 desktop tests in every lane, with exact coverage of all 16 gated projects. ReactiveDB was in alpha at the time of this evidence.

## Status on 30 December 2026

The [F1 beta checklist](readiness-audit/F1-beta-checklist.md) ties each requirement to its evidence and remaining candidate gates. The [beta support matrix](ExtendedPlatforms.md), [capacity profile](capacity-soak.md) and [security review](security-review.md) define the scope for those gates. The local browser run timed out in five WebKit cases, and the allocated-checkpoint kill drill hit Windows sharing violations. The hosted browser engines and both [one-hour capacity runs](capacity-soak.md#one-hour-hosted-runs) passed for `44bd038ab` in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). On 31 December 2026 the owner accepted three known limits: the [desktop SQLite FTS5 advisories](security-review.md#native-dependency-findings), the [upstream macOS symbol warnings](PlatformVerification.md#known-upstream-warning-macos-26-arm64-net-11-native-aot) and emulator or simulator evidence instead of physical devices.

The [ext4 virtual-machine trials](power-loss-experiment.md#results-on-30-december-2026) preserved every acknowledged commit in the encrypted checkpoint and all three data-key rotation cuts. The [R07](readiness-audit/R01-R08.md#r07--establish-power-loss-durability) and [R16](readiness-audit/R09-R16.md#r16--allocated-pages-reclamation-and-scale) audits record the test scope and remaining qualification. A separate [low-memory VM run](evidence/paged-low-memory/method.txt) verified a 257,802,240-byte `ReactiveDB.Paged` file with 16 million rows on a guest configured with 244 MiB RAM and reporting 184,672 KiB usable RAM. The [two-computer acceptance](TwoComputerAcceptance.md) passed 24/24 outcomes over both directions and counts for the tested link and synchronization scenarios.

<a id="open-readiness-checklist"></a>

## Pre-beta readiness checklist

The [alpha.2 publication](https://github.com/ChrisPulman/ReactiveDB/actions/runs/53064350764) was the compatibility baseline for beta qualification. The [candidate gates](readiness-audit/F1-beta-checklist.md) and [evidence ledger](readiness-audit/R25-evidence.md) record the checks planned for beta artifacts. Issues #339 and #340 are closed. The following rows preserve the pre-beta checklist.

| ID | Evidence | Required before closure |
| --- | --- | --- |
| R22 [#339](https://github.com/ChrisPulman/ReactiveDB/issues/339) | [Security audit](readiness-audit/R17-R24.md#r22--security-review-and-malformed-inputs) | Review the final dependency graph, inspect notices and verify signed updates. The owner accepted the desktop SQLite 3.55.0 FTS5 finding as a known limit. Replace the provider when a corrected version is available. Row-level policy is outside the current grant model. |
| R23 [#340](https://github.com/ChrisPulman/ReactiveDB/issues/340) | [Signed rehearsal](readiness-audit/R17-R24.md#r23--signed-release-supply-chain) | Repeat signing, provenance, symbol validation and clean installation of the exact release artifacts on both targets. |
| R25 [#342](https://github.com/ChrisPulman/ReactiveDB/issues/342) | [F1 beta checklist](readiness-audit/F1-beta-checklist.md), [R01–R08](readiness-audit/R01-R08.md), [R09–R16](readiness-audit/R09-R16.md), [R17–R24](readiness-audit/R17-R24.md), [IoT](readiness-audit/IoT.md) | Record one merged SHA, strict clean build, package, recovery, compatibility, platform, performance and signing results. Publish scope, limits and verified artifact identities. Remove this row only after acceptance and record the results in #342. |

## Completed requirements

These requirements left the open checklist on 31 December 2026, after a check of every acceptance criterion against tests and CI runs. Completion applies to the scope in the linked inventories, including their documented limits.

| ID | Evidence | Result |
| --- | --- | --- |
| R14 [#331](https://github.com/ChrisPulman/ReactiveDB/issues/331) | [SQL witnesses](SqlConformance.md), [queries](QueryConformanceInventory.md), [review](readiness-audit/R14-review.md) | [Tasks 5, 7 and 13](readiness-audit/F1-preliminary-review.md#review-tasks-and-outcomes) are done: `SqlViewSourceTests`, `GroupedCorrelationTests`, `WindowClauseExpressionsTests` and `ConnectionTemporaryTests`. `SqlInsertOrdinalTests` covers positional `INSERT ... SELECT` with repeated column names. It passed on Windows and Linux. The integrated CI run passed in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343). |
| R15 [#332](https://github.com/ChrisPulman/ReactiveDB/issues/332) | [Types, functions and recovery](TypeFunctionConformanceInventory.md) | [Tasks 2, 4, 8 and 14](readiness-audit/F1-preliminary-review.md#review-tasks-and-outcomes) are covered by `DoubleIdentityTests`, `DeclaredExpressionTypesTests`, `NumericRangeEndTests` and `ValueHashTests`. The [remaining release evidence](TypeFunctionConformanceInventory.md#remaining-release-evidence) covers the completed type and function evidence. Collations apply to every operator, and the packaged Native AOT consumer passed on both targets in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343). |
| R18 [#335](https://github.com/ChrisPulman/ReactiveDB/issues/335) | [Operator inventory](vectorized-execution.md), [equivalence, cancellation and allocation](readiness-audit/R18-qualification.md) | The platform lanes and the performance comparison passed for `6da1fa54` in [run 52507338115](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52507338115). OPTIMIZER-09, 10, 14 and 16 have [tests and documented limits](readiness-audit/R18-qualification.md#acceptance-evidence-limits). The shared memory budget is implemented and tested on Windows and Linux, including `MemoryBudgetTests`. The integrated CI run passed in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343). |
| R19 [#336](https://github.com/ChrisPulman/ReactiveDB/issues/336) | [Interchange](InterchangeInventory.md), [columnar formats](ColumnarFormatInventory.md), [Parquet limits](parquet-reader.md#limits), [host and security checks](#security-and-host-inventory) | [Tasks 10, 11 and 12](readiness-audit/F1-preliminary-review.md#review-tasks-and-outcomes) are done and HOST-01 passed. The Parquet writer [splits pages and row groups by size](parquet-write.md#page-and-group-sizes) to stay within the reader’s size limits. The [shell drill](shell-drill.md) exercised `-allow-files` with Parquet and a complete database on Windows x64 with .NET 11. The hosted storage exchange and the desktop association check (HOST-06) passed for `44bd038ab`. The remaining interchange work is merged and passed in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343). Open formats and extension families are listed as limits in the inventory. |

The approved limits are [one writable database per transaction](Attachments.md) and no Arrow C stream. Joins and keyed recursion may run more slowly after spilling to enforce the memory limit.

## Security and host inventory

These rows describe the scope of earlier checks and the gates planned for the beta revision.

| ID | Evidence | Remaining check |
| --- | --- | --- |
| SEC-01 | `RestrictedSqlSessionTests.SuppliedCsvIsTheOnlyGrantedInput` | Passed on both targets. One granted CSV opens once. An alias, indirect view, path and redirect-capable resource fail with zero forbidden opens or HTTP requests. |
| SEC-02 | `SqlAcceptanceTests.ParameterTextStaysPrivate` | Passed on both targets, including rejected arity and log redaction. |
| SEC-03 | `SqlAcceptanceTests.JoinFailureRollsBack`, `SqlPackedJoinTests.ResourceFailuresReleaseTheJoin` | Passed on both targets, including rollback, release and a subsequent read. |
| SEC-04 | `MalformedInputFuzzTests.RecoveryRejectsCorruptCheckpointBytes`, `MalformedInputRegressionTests.RetainedCheckpointsAreInvalidData`, `ReaderMutationTests.AvroFilesStayWithinLimits`, `ReaderMutationTests.OrcFilesStayWithinLimits`, `ReaderMutationTests.WorkbooksStayWithinLimits`, `ReaderMutationTests.SqlFilesStayWithinLimits` | Met. The seeded tests cover ReactiveDB files, Parquet, Avro, ORC, XLSX, the SQL file readers and the other core readers. |
| SEC-05 | `SqlRoleTests.RevocationStopsDelivery`, `DatabaseLinkSessionTests.ReauthorizesEverySubscriptionEmission` | [SQL roles](Roles.md) check policy at query binding and result delivery. A link grant covers its remote session. The library suite passed on .NET 10 and 11 on Windows, Linux and macOS in [run 52507338115](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52507338115). |
| SEC-06 | [Encrypted storage](EncryptedStorage.md), `EncryptedRotationTests.RotationKeepsReadersAndRetiresTheOldKey`, `EncryptedRotationTests.EveryCrashStateRecovers`, `EncryptedTamperingTests.PagesCannotMove`, `ProcessRecoveryTests.RecoverAfterExitDuringKeyRotation` | Pass on Windows x64 with .NET 11 in full and .NET 10 for the storage tests, including the packaged Native AOT consumer on .NET 11. The library suite with these tests passed on all 12 lanes in [run 52507338115](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52507338115). Rollback to an older complete version is a [documented limit](EncryptedStorage.md#limits). |
| HOST-01 | [Native AOT storage exchange](../tests/ReactiveDB.StorageExchange/Program.cs), [schema check](../tests/ReactiveDB.StorageExchange/ExchangeRendering.cs) | Passed on Windows x64 with .NET 10 and 11. Each generated-row writer observes a commit after checkpoint. Each reader reopens the file from the other runtime and checks SQL column order, generated property types and exact values. The [exchange](cross-framework-storage.md) passed again on 29 December 2026 after its decoder was corrected for the current payload versions. It now also runs in the Verify workflow on Ubuntu x64. That step passed in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343). |
| HOST-02 | `PreparedSchemaChangeTests.ReplacedColumnIsReadByName`, `PreparedSchemaChangeTests.RemovedColumnIsAnError`, `LiveRealPreparedSchemaTests.PreparedQueryRebindsAfterColumnIsReplaced` | Passed on both targets. A prepared native query reads the replacement column by name after DDL leaves a decoy at its former position, and reports a removed column. The provider test repeats the first case with a registered SQLite provider. |
| HOST-03 | [Pooled connections](connection-pooling.md), [Host03ReturnAfterException](../tests/ReactiveDB.Tests/PooledDatabaseConnectionTests.cs) | A failed transaction returns with private writes, a variable, a pending watch and a credential. The same physical resource must serve a clean session. [State tests](../tests/ReactiveDB.Tests/PooledSessionStateTests.cs) and [pool tests](../tests/ReactiveDB.Tests/DatabaseConnectionPoolTests.cs) cover reset and admission. |
| HOST-04 | `DatabaseLinkStructuralTests.RoundTripsValuesAndSchema` | Passed on both targets. Authenticated one-shot and reactive V1 clients read exact timestamps, decimals, Unicode, nested nulls and the maximum unsigned 64-bit value. A named schema query returns matching column names and types. |
| HOST-05 | `ReconnectingDatabaseLinkTests.DoesNotReplayCommandAfterLostResponse` | Passed on both targets. A loopback server commits and terminates before replying. The caller gets an uncertain outcome, the next connection receives a read and the table contains exactly one write. |
| HOST-06 | `FileAssociationTests`, `RunningInstanceTests`, `OpenDatabaseTests`, `WorkbenchTests`, `UiAssociationEvidenceTests` | Windows command parsing and simulated association tests cover a path with spaces, an apostrophe and Unicode. Workbench tests cover handover, missing and damaged files, and opening a private copy from a write-protected folder. The installed MSI check below runs in `build / Application (win-x64)`. It passed in [run 52865043085](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865043085/job/163655999428). |

### Installed Windows association check

The installer check runs in a fresh, disposable Windows user profile with no
`.dbrx` association at the start. After installation and the first startup,
it verifies the quoted open command, the sole ProgID, the absence of
`UserChoice`, and the effective executable returned by Windows. A runner
that requires manual selection cannot provide this proof.

With ReactiveDB closed, the check passes the full path of
`Café 'stock' database.dbrx` in a folder with a space to Windows `ShellExecute`.
It opens a second real database the same way with the first window still
open. The app's saved recent sources confirm each full path, and Windows UI
Automation counts the live Explorer rows in the original window. The second
launch hands over the file and exits, leaving the original process and one
row per database.

After the app closes, the MSI uninstalls it. The check verifies that the
effective association is gone and compares both database files byte for byte
with their contents before the shell opens. The job log records each
successful phase on a timestamped `HOST-06` line.

## Release acceptance evidence

Review [public API compatibility](api-compatibility.md), [query plans](query-optimization.md), [performance limits](end-to-end-benchmarks.md#ci-performance-gate) and the [security review](security-review.md) on the release candidate. Earlier audits predate grants, remote adapters and query budgets.

### Supporting evidence

| Area | Guides |
| --- | --- |
| SQL and catalog | [Generated columns](GeneratedColumns.md), [macros](SqlMacroArguments.md), [function discovery](FunctionDiscovery.md), [session settings](SessionSettings.md), [shell and diagnostics](ShellAndDiagnostics.md), [shell drill](shell-drill.md) |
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
- [M8 – Reactive database links](https://github.com/ChrisPulman/ReactiveDB/milestone/8)
- [M9 – ReactiveDB V1 storage, connectivity and platform expansion](https://github.com/ChrisPulman/ReactiveDB/milestone/9) covers [eight workstreams and their acceptance conditions](V1Expansion.md). The integration review is complete. Final release qualification was tracked under R25.

### M8 Reactive database links

| Issue | Scope | Acceptance |
| --- | --- | --- |
| [RL1 · #796](https://github.com/ChrisPulman/ReactiveDB/issues/796) | Extend V1 secure links with reactive subscriptions | Verify ordinary requests and reactive sessions on the same V1 endpoint, including malformed frames and unsupported capabilities. |
| [RL2 · #797](https://github.com/ChrisPulman/ReactiveDB/issues/797) | Push versioned query snapshots to multiple clients | Expose WatchQueryAsync and ObserveQuery for granted queries. Multiplex subscriptions and commands. Verify initial state, updates, revocation and cancellation over mutual TLS. |
| [RL3 · #798](https://github.com/ChrisPulman/ReactiveDB/issues/798) | Share observed queries and isolate slow subscribers | Share evaluations per permitted source, bound subscriber memory, coalesce obsolete versions and release watches on final detach. Exercise slow clients and errors. |
| [RL4 · #799](https://github.com/ChrisPulman/ReactiveDB/issues/799) | Reconnect and restore subscriptions without replaying writes | Publish connection state, detect loss, reconnect with bounded jitter and restore current snapshots. Verify terminal failures, cancellation and uncertain command outcomes. |
| [RL5 · #800](https://github.com/ChrisPulman/ReactiveDB/issues/800) | Integrate push subscriptions with desktop sharing and dashboards | Support live desktop hosts and dashboards, keep V1 compatibility, document LAN and internet patterns and update diagrams. Verify with TUnit. |

**Evidence for each issue, 27 December 2026.** The named tests run on .NET 10 and .NET 11. They use real loopback sockets with mutual TLS unless a controlled in-memory transport is needed to fix the order of events. The CI tests do not cover routing between two computers. A separate program does: on 29 December 2026 it passed all 12 cases between two Windows computers in both directions. See [Two-computer acceptance](TwoComputerAcceptance.md).

| Issue | Proven by |
| --- | --- |
| #796 | `DatabaseLinkReactiveTests.PreservesVersionOneOneShotClients` serves both modes on one endpoint, and `RejectsUnsupportedReactiveCapability` keeps ordinary requests usable. `DatabaseLinkWireTests` covers fixed version 1 bytes, malformed frames, bounds and identifiers. `DatabaseLinkSessionTests` covers duplicate identifiers, the authenticated stream and unresponsive peers. |
| #797 | `MultiplexesSubscriptionsAndCommands`, `PublishesAcrossIndependentClients`, `DeniesUnregisteredSubscriptions`, `RevocationPreventsFurtherSnapshots`, `CancelsPendingSubscriptionWithoutClosingSession` and `PublishesDurableFileCommits`. `DatabaseLinkLossTests.CancellationDuringWriteKeepsConnection` protects the other callers of a connection. |
| #798 | `DatabaseLinkSubscriptionManagerTests` covers one shared source, the current snapshot for joining watchers, slow watchers, release after the last one, and failed or ended sources. `LinkReactiveTests.ReplacesRulesTogetherWithTheirObservations` keeps clients with different permissions apart. |
| #799 | `ReconnectingDatabaseLinkTests` covers states, jitter and its bounds, terminal failures, cancellation, restored watches, disposal, and commands that are sent once. `ReportsUncertainCommandWhenClientCloses` checks the result of an interrupted command. |
| #800 | `LinkReactiveTests`, `LinkObservationTests`, `DashboardFeedTests` and `ShareTests` cover desktop hosts, pushed tiles, withdrawal, lost connections and recovery. `ShareTests.AsksAnOrdinaryServer` uses a server without live queries. |

Recheck [reactive links](ReactiveLinks.md) on both target frameworks. Include positive and negative TUnit cases, coverage, simultaneous readers and writers, and a disconnected client. Retain the candidate results with R25. Incremental deltas, durable change feeds, additional transports and database replication remain separate future work.
