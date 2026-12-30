# IoT and enterprise deployment requirements

These are acceptance criteria for R25. Each result must identify the exact commit, package hash, runtime, operating system, architecture, hardware, dataset, client count, durability configuration and measurement interval. The original audit at `bed4da13` is historical. PR #809 implements S1–S13, T1–T5, V1–V8 and X1–X14; the coordinator reports 26,717 library tests passing with exact 100% line and branch coverage on both targets, all examples compiling and all 22 performance cases passing after recheck. Those engine results do not establish deployment-specific capacity or latency. All 12 CI lanes passed for `6da1fa54` in [run 52507338115](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52507338115). F1 and R25 remain pending for the integrated revision.

The [F1 checklist](F1-beta-checklist.md) links the merged-candidate gates. The [local capacity profile](../capacity-soak.md) bounds a fixed dataset and one owner on the tested computer. The [two-computer acceptance](../TwoComputerAcceptance.md) passed 24/24 cases over two directions and qualifies those Windows link and synchronization paths. These results leave the telemetry, saturation and Internet deployment scenarios below for deployment-specific verification.

## Telemetry ingestion and concurrent clients

Use a stable event identity, such as a device identifier and monotonic sequence number. Keep device time separately from arrival time. Test clock rollback, duplicate delivery, late events, sequence rollover and interrupted connections. Validate unique keys and record the policy for a repeated key with different data.

1. Drive multiple independent producers through a shared database owner while readers query the latest value, an interval for one device and a fleet aggregate. Include a slow subscriber and a client that cancels before admission.
2. Bound queue capacity, batch size and maximum wait. Measure time spent waiting for admission separately from time to durable acknowledgement. Never acknowledge a row merely because a queue accepted it. Document the outcome of cancellation after admission.
3. Inject validation failures, competing writes, disk exhaustion, process exit and reconnects. Match every acknowledged event to recovered contents. Failed atomic transactions must leave no partial rows. Reconcile unknown outcomes by event identity before retrying. Never replay an arbitrary user callback.
4. Compare the same events with one transaction per event, bounded batches and bulk import. Record committed rows per second, bytes allocated per row, working set, journal growth, checkpoint pauses, p50/p95/p99 commit latency and concurrent query latency. Include saturation and recovery. Set deployment-specific latency and loss budgets before accepting a run.

A shared in-process writer does not prove multi-process file access. Test independent network clients against a single owner, including bounded shutdown, isolation between sessions and fair progress under contention. Preserve the file ownership contract until a separate interprocess protocol has been qualified.

## SQLite access and migration

Managed SQLite access and migration tests now include generated-column, layout, expression, affinity, import and diagnostics witnesses in the library suite. Retain [SqliteGeneratedMigrationTests](../../tests/ReactiveDB.Tests/SqliteGeneratedMigrationTests.cs) and [SqliteDiagnosticsIntegrityTests](../../tests/ReactiveDB.Tests/SqliteDiagnosticsIntegrityTests.cs) alongside the current [SQL integration](../SqlIntegration.md) contracts. Treat direct read/write interoperability and migration as separate acceptance tests. Use the [SQLite file format](https://www.sqlite.org/fileformat.html) and an independent reference implementation to generate fixtures. Use a consistent source snapshot. An active database may depend on a journal or WAL. Copying the primary file alone can omit committed data. The [SQLite backup interface](https://www.sqlite.org/backup.html) describes how a source application can produce a consistent snapshot.

- Inventory tables, indexes, foreign keys, constraints, generated columns, views, triggers, collations, virtual tables and row identity. Report unsupported features before publication. Test rowid aliases, composite keys, WITHOUT ROWID tables, UTF-8 and UTF-16 text, overflow pages and page-size boundaries.
- Reconcile source storage classes with target types explicitly. Preserve NULL, empty strings, zero-length blobs, signed 64-bit values, timestamps and exact decimal representations. Avoid locale-sensitive conversion. Test malformed page references and cycles under memory limits.
- Compare ordered and unordered ingestion into typed tables. Measure maintaining secondary indexes during import against deferred construction where supported. Include the index build, durability and final validation in elapsed time. Benchmark latest-value, time-range and aggregate queries before choosing a layout.
- Reconcile row counts and a canonical, type-tagged comparison of keys and values. Validate constraints and reference integrity, reopen the destination and compare again. Publish an atomic result only after validation. For resumable batches, persist the source identity and committed boundary together and test idempotent restart.
- Exercise live reads, writes, transaction rollback, external writers and lock contention against reference SQLite clients. A successful snapshot import establishes none of these live-access guarantees.

## Local caching

Define ownership, memory and entry limits, expiration or version-based invalidation and behavior when a value exceeds the budget. Cache only deterministic results with a complete identity. Include database, committed version or immutable table identity, schema, parameters and authorization context where applicable. Exclude uncommitted changes and isolate different clients. Confirm that rollback, drop and recreate, eviction, concurrent misses and cancelled fills cannot expose stale or partial results. Compare cold and warm reads with the same uncached workload. Report retained memory separately from allocations.

## Linked databases

Exercise same-process, same-host, LAN and Internet paths independently. The database owner must retain control of each file. Authenticate both peers before accepting requests, validate server identity and certificate chains, restrict each identity to its allowed operations and isolate independent sessions. Apply the [.NET TLS guidance](https://learn.microsoft.com/en-us/dotnet/core/extensions/sslstream-best-practices). Document certificate issuance, rotation, revocation, trust stores and audit event retention.

Require rejection tests for untrusted, expired, revoked and wrong-host certificates, missing client credentials, unauthorized operations, truncated frames, oversized responses and cancellation. Measure slow-reader backpressure, reconnect behavior and maximum memory per connection. Never log secrets or raw telemetry in authentication errors. Treat a lost commit response as indeterminate. Test reconciliation before replay. Report exactly which operations support transactional guarantees across a link. D4 explicitly limits each transaction to one writable database. A collection of independent remote commits cannot establish distributed atomicity. Preserve ordinary and reactive V1 paths and review M8/M9 platform and transport evidence before qualifying a deployment. The optional Arrow C stream is excluded by approved D2 scope.

## Release decision

Require the public package consumer on both target frameworks, exact library coverage, a clean analyzer run, independently reproducible performance evidence and results for every claimed platform. Record failures and exclusions in the release evidence. Leave R25 open while any required scenario lacks implementation or qualifying results.
