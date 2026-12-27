# Production readiness

ReactiveDB remains under development. Production readiness requires evidence for every open release blocker below, including the full engine scope already requested for this project. Passing coverage alone does not establish correctness, durability or operational suitability.

The blocker tables list open work only. Use separate worktrees and agents for independent tasks. Group related changes into larger PRs so they share a CI run. Remove a task only when its acceptance conditions pass for the reviewed implementation and its PR records the evidence. Preserve task identifiers in PR descriptions and commit messages so Git history supplies the completion record. Do not renumber remaining tasks. Split a large task into individually testable follow-up tasks before implementation and retain its original scope until all follow-ups are verified.

## Status on 27 December 2026

[PR #809](https://github.com/ChrisPulman/ReactiveDB/pull/809) implements S1–S13, T1–T5, V1–V8 and X1–X14. The [engine results](readiness-audit/EngineQualification.md) cover 26,717 library tests per target, 100% line and branch coverage, all documented C# examples and all 22 performance cases. The 12 platform CI lanes are running. ReactiveDB remains in alpha.

## Open readiness checklist

| ID | Evidence | Required before closure |
| --- | --- | --- |
| R14 [#331](https://github.com/ChrisPulman/ReactiveDB/issues/331) | [SQL witnesses](SqlConformance.md), [queries](QueryConformanceInventory.md), [review](readiness-audit/R14-review.md) | Correct SQLFRONT-01, verify operational drills and access revocation in EXTRA-06. |
| R15 [#332](https://github.com/ChrisPulman/ReactiveDB/issues/332) | [Types, functions and recovery](TypeFunctionConformanceInventory.md) | Resolve TYPES-06 mixed-list inference, STRINGS-13 percent decoding and the outstanding cases in the inventory. Verify the packaged matrix. |
| R18 [#335](https://github.com/ChrisPulman/ReactiveDB/issues/335) | [Operator inventory](vectorized-execution.md), [equivalence, cancellation and allocation](readiness-audit/R18-qualification.md) | Reconcile OPTIMIZER-09, 10, 14 and 16 with the specification and review the integrated plans. The performance gate passed. |
| R19 [#336](https://github.com/ChrisPulman/ReactiveDB/issues/336) | [Interchange](InterchangeInventory.md), [columnar formats](ColumnarFormatInventory.md), [host and security checks](#security-and-host-inventory) | Verify lost-acknowledgement recovery, outstanding host contracts, packaged Native AOT and platform support. |
| R25 [#342](https://github.com/ChrisPulman/ReactiveDB/issues/342) | [F1](readiness-audit/NodeTasks.md#status), [R01–R08](readiness-audit/R01-R08.md), [R09–R16](readiness-audit/R09-R16.md), [R17–R24](readiness-audit/R17-R24.md), [IoT](readiness-audit/IoT.md) | Review R01–R24 on one merged revision, resolve blockers, run the clean checkout, upgrade, recovery, package and CI gates and publish support and limits. |

The approved limits are [one writable database per transaction](Attachments.md) and no Arrow C stream. Joins and keyed recursion may run more slowly after spilling to enforce the memory limit.

## Security and host inventory

A partial row names the closest test and the behavior still to verify. These gaps have no approved exception.

| ID | Evidence | Remaining check |
| --- | --- | --- |
| SEC-01 | `CsvAutoQueryTests.DetectsDialect`, `FileGrantTests.MissingGrantAndOrdinaryQueryRemainDenied`, `SqlHttpIntegrationTests.RejectsRedirectWithoutDisclosingEitherUrl` | In one restricted session allow only the supplied stream and deny aliases, indirect views, paths and redirects without side effects. |
| SEC-02 | `SqlAcceptanceTests.ParameterTextStaysPrivate` | Passed on both targets, including rejected arity and log redaction. |
| SEC-03 | `SqlAcceptanceTests.JoinFailureRollsBack`, `SqlPackedJoinTests.ResourceFailuresReleaseTheJoin` | Passed on both targets, including rollback, release and a subsequent read. |
| SEC-04 | `MalformedInputFuzzTests.RecoveryRejectsCorruptCheckpointBytes`, `MalformedInputRegressionTests.RetainedCheckpointsAreInvalidData` | Keep seeded fixtures and time and memory bounds in the final run. |
| SEC-05 | `DatabaseLinkSessionTests.ReauthorizesEverySubscriptionEmission` | Revoke a SQL role after preparation across direct reads, views, watches and cached plans. A link grant covers only the remote session. |
| SEC-06 | Gap. Parquet encryption covers a different file format. | Rotate database keys with a pinned snapshot, recover interrupted writes and reject modified or transplanted pages. |
| HOST-01 | [AOT storage exchange](../tests/ReactiveDB.StorageExchange/Program.cs), `SubscriptionLifetimeTests.ConcurrentLifetimes` | Publish a single generated-row application that also subscribes and verifies the reopened schema on both targets. |
| HOST-02 | `SqlPreparedCteTests.ParameterApiUsesSuppliedSnapshot` | Re-execute through a provider after changing a dependent column and exclude stale ordinals. |
| HOST-03 | Gap. No pooled session reset witness. | Return an active connection after an exception and prove isolation of writes, variables, watches and credentials for the next borrower. |
| HOST-04 | `DatabaseLinkTests.SerializesScalarsWithoutStringification` | Verify schema and structural round trips for timestamps, decimals, Unicode, nested nulls and unsigned integers above 2^53. |
| HOST-05 | `ReconnectingDatabaseLinkTests.DoesNotReplayCommandAfterLostResponse`, `ReconnectingDatabaseLinkTests.ReportsUncertainCommandWhenClientCloses` | Drop the acknowledgement after a proven commit and check the receipt or unknown outcome and exactly one write. |
| HOST-06 | `FileAssociationTests.DesktopEntryEscapesPaths`, `FileAssociationTests.LinuxInstallsFreshAssociation`, `FileAssociationTests.LinuxUnregistersOnlyItsOwnChanges` | In an isolated desktop profile install, open a quoted path with spaces exactly once and remove the association. |

## Release acceptance evidence

Review [public API compatibility](api-compatibility.md), [query plans](query-optimization.md), [performance limits](end-to-end-benchmarks.md#ci-performance-gate) and the [security review](security-review.md) on the release candidate. Earlier audits predate grants, remote adapters and query budgets.

### Supporting evidence

| Area | Guides |
| --- | --- |
| SQL and catalog | [Generated columns](GeneratedColumns.md), [macros](SqlMacroArguments.md), [function discovery](FunctionDiscovery.md), [session settings](SessionSettings.md), [shell and diagnostics](ShellAndDiagnostics.md) |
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
