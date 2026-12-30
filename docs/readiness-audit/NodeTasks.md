# Remaining engine tasks

**V1 coordination for all nodes.** Read [M9 and issues #801–808](../V1Expansion.md) before claiming platform, R16 storage, R18 vector execution, M8 transport or synchronization work. Preserve the `.dbrx` extension, current file readers, V1 ordinary and reactive endpoints and public observation APIs. Keep ReactiveDB.UI desktop-only. Do not add 32-bit OS targets. Coordinate changes to storage framing, session authorization, browser recovery and package gates with the M9 owners. Record actual OS, device and TUnit evidence against the relevant issue before marking it verified. Include M9 in R25.

**Coordination update for all nodes.** [M8, RL1–RL5](../ProductionReadiness.md#m8-reactive-database-links) tracks [issues #796–800](https://github.com/ChrisPulman/ReactiveDB/milestone/8). The reactive links team owns the V1 protocol extension, shared snapshot delivery, reconnect, desktop host and client, link tests and diagrams. Check those issues before taking overlapping work. Preserve the ordinary V1 request path and reactive mode together when integrating engine changes. Include M8 evidence in R25 review. The baseline below predates this workstream.

Baseline: `895314cb2`, 25 December 2026. This is the work list for [#331](https://github.com/ChrisPulman/ReactiveDB/issues/331) (R14), [#332](https://github.com/ChrisPulman/ReactiveDB/issues/332) (R15), [#335](https://github.com/ChrisPulman/ReactiveDB/issues/335) (R18), [#336](https://github.com/ChrisPulman/ReactiveDB/issues/336) (R19) and [#342](https://github.com/ChrisPulman/ReactiveDB/issues/342) (R25). Milestones M1, M2 and M6 have no open issues.

To issue a task, send the node: "Read `docs/readiness-audit/NodeTasks.md`. Follow the rules and complete task ID. Do nothing else."

## Rules for every task

1. Check the current source and tests before writing code. If the behavior already exists, add only the missing evidence and say so.
2. Use pure C# that is compatible with Native AOT and trimming, on `net10.0` and `net11.0`. Do not add native libraries, runtime code generation or reflection-based discovery.
3. Build with `dotnet build ReactiveDB.slnx -c Release -warnaserror`. There must be zero warnings. Do not add suppressions, `NoWarn` entries or severity changes. Stop and report if a rule cannot be met.
4. Use TUnit and its assertions only. Pair each success case with an error case. Persistent changes also need journal replay and checkpoint reopen tests.
5. Line and branch coverage must be exactly 100% on both targets. Remove unreachable branches.
   - `dotnet run --no-build --project tests/ReactiveDB.Tests -c Release -f <tfm> -- --coverage --coverage-output-format cobertura --coverage-output coverage.xml` (add `--maximum-parallel-tests 4` for `net11.0`)
   - `dotnet run --file scripts/VerifyCoverage.cs -- tests/ReactiveDB.Tests/bin/Release/<tfm>/TestResults/coverage.xml`
6. Run `dotnet run --file scripts/TestPackageConsumer.cs -- <tfm>` for both targets. This is the packaged Native AOT check. On Windows, the Visual Studio Installer folder must be on `PATH` so that `vswhere.exe` is found.
7. Keep the performance limits: at most 15% more time and 10% more allocated bytes than the base revision.
8. New catalog content needs a payload format version that is written only when the feature is used. Existing files must still open.
9. Do not name other database products as the model for a feature in code, documents or test names. Connector and file format names are fine.
10. Do not edit `docs/ProductionReadiness.md`, `docs/SqlConformance.md`, `docs/QueryConformanceInventory.md`, `docs/TypeFunctionConformanceInventory.md`, `docs/InterchangeInventory.md`, `docs/ColumnarFormatInventory.md` or `docs/vectorized-execution.md`, unless the task owns that file. Put the text for them in your report. The coordinator merges it.
11. Do not commit, push, switch branches or open PRs.
12. Report the behavior added, criteria covered, test counts and coverage for each target, Native AOT result, checks you did not run, and open questions.

## Status

See the [F1 beta checklist](F1-beta-checklist.md) for the current evidence and candidate gates.

[PR #809](https://github.com/ChrisPulman/ReactiveDB/pull/809) implements S1–S13, T1–T5, V1–V8 and X1–X14. [Engine qualification](EngineQualification.md) records 26,717 passing library tests per target, exact coverage, compiled examples and 22 passing performance cases. [R1](EngineQualification.md#r1-evidence-check) mapped 266 criteria. The three defects that R1 reproduced now have regression tests.

Pull requests #813, #814 and #815 add reactive links, paged and browser storage, roles, encrypted files, pooling, spilling and parallel aggregation. The [preliminary review of 28 December 2026](F1-preliminary-review.md) checked R01–R24 on that state. It corrected defects and records the outcomes of the [16 review tasks](F1-preliminary-review.md#review-tasks-and-outcomes). Integrated release qualification remains open.

**F1 [#342](https://github.com/ChrisPulman/ReactiveDB/issues/342)** remains open. On one merged revision complete the following checks.

1. Confirm the preliminary review of R01–R24 on the merged revision, including M8, M9 and engine review fixes. Resolve the documented evidence gaps and release defects.
2. Verify a clean Release build, tests, exact coverage, examples, packages, Native AOT consumers, upgrades and crash recovery. Include the Linux full-volume drill and portable reopen checks.
3. Confirm all 12 CI lanes on that revision. The review found no revision with all lanes complete and green. Record the artifacts and performance comparison. Publish support, compatibility, D2, D4 and spill costs.
4. Remove each verified blocker in a reviewed change before closing #331, #332, #335 and #336. #335 needs the platform lanes and the performance comparison. The other three also need their remaining tasks. Close #342 last.

The task tables below record the original starting points and acceptance criteria. They are historical.

## Order

Each node works down its own column. The tasks in one row can run together. Merge and run the full gates after each row.

| Wave | n2: SQL (R14) | me: types and catalog (R15, R14) | n3: execution (R18) | n4: interchange (R19) |
| --- | --- | --- | --- | --- |
| 1 | S1 | T1 | V1 | X1 |
| 2 | S2 | S9 | V2 | X2 |
| 3 | S3 | T2 | V3 | X3 |
| 4 | S4 | S8 | V4 | X4 |
| 5 | S5 | T3 | V5 | X5 |
| 6 | S6 | T4 | V6 | X6 |
| 7 | S7 | T5 | V7 | X7 |
| 8 | S10 | R1 | Review R1 | X8 |

X9 to X14 are in scope. Only the Arrow C stream is optional. F1 is last.

## SQL conformance (R14, #331)

| ID | Work and starting point | After | Accepted when |
| --- | --- | --- | --- |
| S1 | Map SQLFRONT-01 to 17, DDL-01 to 15, DML-01 to 16, SELECT-01 to 15, AGGREGATE-01 to 10 and OPS-01 to 12 to tests. No test or document cites the SQLFRONT, DDL, DML, AGGREGATE or OPS IDs today. Owns `docs/SqlConformance.md`, `R14-review.md` and `SqlConformanceScopeTests.cs`. | None | Each ID links to a passing semantic test and error test, or to a task here. Add tests for behavior that works but has no evidence. |
| S2 | Add SQL diagnostics with stable codes and source spans. Errors are mostly plain `FormatException`. Specification 05.9. | S1 | SQLFRONT-05, 10, 15 and 16. Digit separators work and an ambiguous name lists its candidates. UTF-16 offsets and lines agree for CRLF and LF. The session is usable after an error. Existing exception types still match. |
| S3 | Keep `BEGIN` to `COMMIT` open across calls on one connection. Today it works only inside one script. `SqlBatchExtensions.cs`, `DatabaseConnection.cs`. | S2 | SQLFRONT-11, 13 and 14: a script is parsed fully before it runs and returns its query results. Defined state after a failed statement, commit, rollback, savepoints, cancellation, disposal and reopen. |
| S4 | Add `RESTRICT` and `CASCADE` for tables and views. Cascade exists only for schemas. `DatabaseTransaction.Definitions.cs`. | S1 | DDL-10. `RESTRICT` fails without changes. `CASCADE` publishes one commit. Older snapshots stay readable. |
| S5 | Close the binding gaps: general lateral table functions (`SqlLateralSources.cs`), macro scope in nested queries, and declared types for join views. | S1 | DDL-12a, DDL-12b, AGGREGATE-08 and 10. A caller column with the name of a macro variable keeps its value. Windows work over grouped results. Correlated calls keep unmatched left rows. View types survive reopen without reading rows. |
| S6 | Finish recursion: volatile definitions and type reconciliation across mutually recursive members. | S1 | Replay gives the same result. Early `LIMIT` stops work. Widening and overflow are tested across members. |
| S7 | Add generated columns and `CREATE TYPE`. Neither exists natively. Specification 06.5 and 06.11. | S4 | DDL-08 and 13. Cycles are rejected. Unsupported `STORED` fails clearly. Both recover from journal and checkpoint. |
| S8 | Extend settings with scope, reset and `TimeZone`. `SqlSession.Limits.cs`, `SqlInformation.Settings.cs`. | S2 | OPS-05. An invalid value keeps the old value. No setting is accepted without an effect. |
| S9 | Complete the function catalog. About 85 to 90 names from the specification are not in the signature files, including `concat`, `typeof` and `row_number`. `SqlSignatures*.cs`. | T1 | A test proves that each callable name is listed with arity, return type and volatility. |
| S11 | Accept a select-list alias without `AS`, such as `SELECT a + b total FROM t`. It fails today with "Unexpected token". | S1 | Works for expressions, calls, windows, subqueries and quoted names, also in views and `CREATE TABLE AS`. A reserved word still ends the expression. Ambiguous text keeps its current meaning. |
| S12 | Finish OPS-12: the operational drill matrix with validation after reopen, a diagnostic bundle in one command, and statement correlation, timeout and shutdown events in the log. | S10 | Each drill runs on every CI platform, reopens the file and compares its content. The bundle contains no statement text, values or secrets. |
| S13 | Accept quoted table and column names in DDL and DML (IO-11), and the table aliases that fail today: `DELETE FROM t x`, `FROM t "x"` and `INSERT INTO t x`. Also accept `ORDER BY` on a group key that the result renames or leaves out (`SELECT p AS v FROM t GROUP BY p ORDER BY p`), and name the missing table when a query reads one. | S11 | Quoted names with spaces, dots, keywords and case work in tables, keys, indexes, views, COPY, EXPORT and IMPORT, and survive reopen. |
| S10 | Add the administration surface: diagnostics log, resource functions and a command-line shell. Specification 20.6, 20.7 and 23.4. | S2, S8, V2, D3 | OPS-04, 08, 09, 10 and 12. A recreated table gets a new identifier. The shell publishes and runs with Native AOT on both targets. |

## Types and functions (R15, #332)

| ID | Work and starting point | After | Accepted when |
| --- | --- | --- | --- |
| T1 | Map TYPES-01 to 16, MATH-01 to 17, STRINGS-01 to 18, TIME-01 to 16 and NESTED-01 to 21 to tests. No STRINGS or NESTED ID is cited today. Owns `docs/TypeFunctionConformanceInventory.md`. | None | Each ID links to passing tests or to a task here. The TYPES-16 matrix runs on both targets with Native AOT. |
| T2 | Review the numeric overloads. | T1, S9 | MATH-01 to 16 are tested by input type for null, empty, overflow and declared result type. |
| T3 | Remove the remaining inference from values: dynamic aggregate names, mixed navigation defaults and dynamic JSON. `ReductionSchemas.md`, `CollectionDeclarations.md`. | T1 | Empty, all-null and populated inputs declare the same type, or fail at binding with a documented reason. |
| T4 | Add settings for IEEE division and integer division, and SQL checkpoint calls. No such settings or bindings exist. Specification 11.2.1 and 11.7. | S8 | MATH-02 in both modes. The current `//0` null result remains the default. A checkpoint from SQL survives reopen. |
| T5 | Add codecs for extension types other than geometry. An unknown codec fails recovery today. `SqlExtensionStorage.cs`, specification 10.3. | T1, D1 | A codec round-trips through journal and checkpoint. With a missing codec, the catalog can be inspected and only reading the value fails. |

## Vectorized execution (R18, #335)

| ID | Work and starting point | After | Accepted when |
| --- | --- | --- | --- |
| V1 | Correct the operator matrix. Record what the binder accepts, the expected `EXPLAIN` text and each fallback. Owns `docs/vectorized-execution.md`. | None | OPTIMIZER-07, 15, 16 and 17 compare row, scalar batch and vector results, including empty input, filtered tails and DOUBLE errors. |
| V2 | Add a query resource manager with byte reservations, then spill for sorts. There is no spill code today. `SqlVectorizedPlan.FullSort.cs`, specification 16.8. | V1 | OPTIMIZER-11 and 13. `range(100000)` sorts exactly under a small budget. Reservations and owned files reach zero after success, disposal, cancellation, quota failure and corrupt spill data. |
| V3 | Lower SQL equality joins to batches and add partitioned parallel execution with spill. `IntegerJoinExtensions.cs`, `SqlJoinChain.cs`. | V2 | OPTIMIZER-08 returns 6 with one worker, several workers and forced spill. Test skew, nullable and composite keys, unmatched outer rows and cancellation. |
| V4 | Spill grouped aggregates, `DISTINCT` and set operations. | V2 | Results and duplicate counts match the row engine under forced spill. Aggregates that cannot spill say so. AGGREGATE-10: approximate aggregates have seeded and merge-order tests. |
| V5 | Lower SQL windows and set operations to the existing integer batch code, with window spill. `IntegerWindowExtensions.cs`, `SqlIntegerSet.cs`. | V4 | Peers and frames are correct across batch and spill boundaries. All six set forms match the row engine. |
| V6 | Give recursive queries batch execution and physical byte limits. `SqlRecursion.cs`. | V4, S6 | Termination, `USING KEY`, limits, cancellation and spill match the row engine. |
| V8 | Spill the state of `USING KEY` recursion. `SqlRecursion.cs`, `SqlRecursiveSpillState.cs`. | V6 | Replacement order, convergence and limits match the row engine under forced spill. |
| V7 | Cover the remaining sources, types and expressions, including files, views, CTEs, derived tables, decimals, wide integers and collations. Include the joins that V3 left. Then qualify R18. | V3, V5, V6, V8 | Every matrix row is batched or has a tested fallback. DOUBLE results match the row engine. Record allocations, peak bytes, spill and cancellation latency on both targets. |

## Interchange and extensions (R19, #336)

| ID | Work and starting point | After | Accepted when |
| --- | --- | --- | --- |
| X1 | Keep declared types in Parquet `COPY` and `EXPORT`. The writer infers types from the first value, rejects decimal and timestamp, and buffers all rows. `SqlTransferFiles.cs`. | None | Empty and all-null BIGINT columns keep their type. DECIMAL(38,18), TIMESTAMP and nested values round-trip. A failure keeps the old file. Update `SqlCopyTests.RejectsUnsupportedValues`. |
| X2 | Skip Hive partitions before opening files. `SqlFileScan.BindTablesAsync` opens every file. | X1 | IO-10. `year=2026` opens no 2025 file. Results match an unpruned scan for nulls, OR, NOT and joins. Document how skipped schemas are checked. |
| X3 | Bind the Parquet metadata functions in SQL. `SqlFileCalls.cs`, `SqlInterchangeRejection.cs`. | X2 | PARQUET-01 and 07. No data page is decoded. Duplicate keys keep their order. Paths cannot leave the granted root. |
| X4 | Add the missing CSV options: `types`, `names`, `comment`, date formats, `force_not_null` and dialect detection. `SqlFileOptions.cs`. | X3 | IO-03. Unknown and duplicate names fail. Comments and quotes work across buffer boundaries. |
| X5 | Add queryable reject tables. Only a callback exists. | X4, S3 | IO-04. Each bad row gives file, record, field and code. Retention is bounded. Cancellation and corrupt compression are never skipped. |
| X6 | Add partitioned and append modes to `COPY TO`. `SqlTransferOptions.cs`. | X1, X2 | Values are encoded safely. Output reads back through X2. A failure publishes nothing. |
| X7 | Add application aggregate functions. No contract exists. | V4, D1 | EXT-05. Results match for any partition count. Each state is disposed once after success, failure or cancellation. |
| X8 | Complete the evidence for PARQUET-06, 15 and 16, EXT-03 and EXT-14, and refresh the inventories. Owns `docs/InterchangeInventory.md` and `docs/ColumnarFormatInventory.md`, which understate Bloom filters, lakehouse readers and table functions. | X1 to X6 | Independent fixtures cover codec, page version and encoding. Failed registration leaves no functions. Two minimal Native AOT apps run. |
| X9 | Read workbooks, Avro, ORC, Iceberg and Delta tables from SQL. The managed readers exist. | X4, D2 | Each adapter registers explicitly, uses the granted root and rejects unsupported features by name. |
| X10 | Read and publish remote files from SQL through `ReactiveDB.Http`. | X4, D2 | IO-09, IO-14, EXT-07 and 13. Host policy applies to every request and redirect. Secrets never appear in errors. |
| X11 | Read and write encrypted Parquet files. `Parquet.Encryption.cs` only rejects them. | X3, D2 | PARQUET-09 with independent fixtures, wrong keys and changed data. |
| X12 | Persist vector and spatial indexes and add locale data. | T5, D2 | EXT-08, 10 and 11, with rebuild and recovery tests. |
| X13 | Attach external databases through the live adapters. | S3, D2 | Reads push filters down safely. Transaction limits across databases are explicit. |
| X14 | Finish the format tails: nested Arrow dictionaries, the optional Arrow C stream, Iceberg v3, and Delta checkpoints, deletion vectors and column mapping. | X8, D2 | PARQUET-13 and independent files for each feature. |

## Release

**[M9 handoff](https://github.com/ChrisPulman/ReactiveDB/milestone/9) for R1 and F1.** The M9 team owns `ReactiveDB.Paged`, `ReactiveDB.Browser`, `ReactiveDB.Sync`, the V1 WebSocket transport, qualification probes and M9 documentation. Coordinate changes to shared code with that team before integration.

- R16 reviewers should check demand paging, binary persistence and indexes against existing `.dbrx` files. Coordinate memory budgets with R18 and compare peak memory and spill results for columnar and vectorized execution.
- Verify WebAssembly storage, optional offline sync and V1 WebSocket links alongside M8. Preserve the existing reactive APIs and all coverage gates.
- Track engine qualification on desktop, mobile, tablet, embedded, Docker and browser targets. Exclude 32-bit operating systems. Keep `ReactiveDB.UI` desktop-only.

The reactive links team owns [M8](https://github.com/ChrisPulman/ReactiveDB/milestone/8) (RL1–RL5, #796–#800). ReactiveDB is in alpha, and M8 extends the V1 protocol. During F1, review the tests and documentation for push snapshots over mutual TLS, bounded shared watches, reconnects without command replay, and desktop host and dashboard support. Coordinate integration with that team to preserve its work in progress.

| ID | Work | After | Accepted when |
| --- | --- | --- | --- |
| R1 | Reconcile all inventories and the audits with the evidence. Record any unproved behavior. | All S, T, V and X tasks | No criterion is without a passing test or an approved limit. |
| F1 | Complete #342: review R01 to R24 again on the merged code, including clean checkout, packages, upgrade, crash drills and all 12 CI lanes. | R1 | All gates pass on one revision. Known limits are published. Then close #331, #332, #335, #336 and #342. |

## Maintainer decisions

| ID | Question | Applies to | Decision or proposal |
| --- | --- | --- | --- |
| D1 | Are extension codecs and aggregate functions public API? | T5, X7 | Yes, with explicit registration and an API review. |
| D2 | Are X9 to X14 in scope? On 19 December these areas were recorded as known limits. The later request asks for full parity. | X9 to X14 | Approved. Include X9 to X14. Only the Arrow C stream is optional. |
| D3 | Does the shell belong to R14? | S10 | Keep it in R14, as a separate project. |
| D4 | Must one transaction write to several attached databases? It is rejected today, and specification 06.3 allows that until a coordinator exists. | R1 | Approved limit. A transaction can write to only one database. See [Attachments](../Attachments.md). |
