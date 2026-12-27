# Remaining engine tasks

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

Complete: S1, T1, V1 and X1 in [#788](https://github.com/ChrisPulman/ReactiveDB/pull/788). S2, S3, S9, X2 and X3 in [#790](https://github.com/ChrisPulman/ReactiveDB/pull/790). S4, S5, S8, T2, V2 and X4 in [#792](https://github.com/ChrisPulman/ReactiveDB/pull/792). S6, T3, T4, V4, X5 and X6 in [#793](https://github.com/ChrisPulman/ReactiveDB/pull/793). S7, S11, T5, V5, X7 and X8 merged in [#794](https://github.com/ChrisPulman/ReactiveDB/pull/794), together with parts of three tasks:

- S10: the shell, the bounded log, the resource functions and stable table identifiers are complete. The operational drills (OPS-12) moved to S12.
- V3: inner and left joins on one integer key are complete. V7 covers the other joins.
- V6: recursion without `USING KEY` is complete. Keyed state moved to V8.

Draft [#809](https://github.com/ChrisPulman/ReactiveDB/pull/809) implements S12, S13, V7, V8 and X9–X14. On 27 December, the Windows x64 Release build had zero warnings. Both targets passed all 26,781 engine tests and 3,637 UI tests. The engine work, shell and adapters reached exact line and branch coverage. The combined gate remains open for links and the M9 platform work. [Run counts and remaining gaps by file](EngineQualification.md) include the full assembly totals.

S13, V8 and X9–X14 meet their functional acceptance criteria on both Windows targets. S12 and V7 remain open for the qualifications below. These results do not establish release readiness across all platforms.

| Task | Evidence and remaining qualification |
| --- | --- |
| S12 | All 11 portable fault drills passed on Windows on both targets with reopen and content checks for three checkpoint formats. Diagnostic bundle and event tests passed. The Linux full-volume drill and cross-platform CI remain open. |
| S13 | Quoted names, aliases, group ordering, missing-table diagnostics, remote COPY, escaped schema lookup, capture labels and dynamic view recovery passed alongside UI export tests. |
| V7 | The vector matrix distinguishes batched child stages from outer row fallbacks. [R18 qualification](R18-qualification.md) records allocations, peak memory, spill and cancellation latency. Slower joins and keyed recursion once they spill are the accepted cost of enforcing the memory limit. Six Windows timing regressions in the long recheck against `459e58db9` still need separate qualification. |
| V8 | `SqlKeyedRecursionSpillTests` compares replacement order, convergence, reductions and limits with row execution. `WideResidentPrefixReportsMemoryLimitOnPromotion` verifies that a retained row too large for a packed block reports `query_memory_bytes` on promotion and releases its reservations. |
| X9 | The managed file adapters test explicit registration, granted roots and named rejection of unsupported features. |
| X10 | HTTP integration tests exercise host policy, redirects, secret redaction, quoted identifiers and create-only COPY. |
| X11 | [Parquet encryption](../ParquetEncryption.md) covers independent fixtures, incorrect keys and tampering. CTR reads require a trusted whole-file digest. |
| X12 | [Persistent index](../PersistentIndexes.md) and [locale](../LocaleCollations.md) tests cover rebuild and recovery. Filtered vector queries use an exact scan. |
| X13 | Live attachments test parameterized filters, residual comparisons, read-only access and redaction. D4 limits writes to one database per transaction. |
| X14 | [Columnar formats](../ColumnarFormatInventory.md) and [SQL integration](../SqlIntegration.md) describe nested Arrow IPC dictionaries, Iceberg v3 and Delta checkpoint, deletion vector and column mapping support. `ArrowDictionaryMapEntryTests`, `IcebergIndependentTests` and `DeltaIndependentTests` cover independently framed or externally written inputs. The optional Arrow C stream (D2) is not provided. |

D1 and D3 follow the proposals below. The maintainer confirmed D2 and D4 on 26 December 2026.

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

| ID | Work | After | Accepted when |
| --- | --- | --- | --- |
| R1 | Reconcile all inventories and the audits with the evidence. `R09-R16.md` still lists completed work as gaps. | All S, T, V and X1 to X8 | No criterion is without a passing test or an approved limit. |
| F1 | Complete #342: review R01 to R24 again on the merged code, including clean checkout, packages, upgrade, crash drills and all 12 CI lanes. | R1 and X9 to X14 | All gates pass on one revision. Known limits are published. Then close #331, #332, #335, #336 and #342. |

## Maintainer decisions

| ID | Question | Applies to | Decision or proposal |
| --- | --- | --- | --- |
| D1 | Are extension codecs and aggregate functions public API? | T5, X7 | Yes, with explicit registration and an API review. |
| D2 | Are X9 to X14 in scope? On 19 December these areas were recorded as known limits. The later request asks for full parity. | X9 to X14 | Approved. Include X9 to X14. Only the Arrow C stream is optional. |
| D3 | Does the shell belong to R14? | S10 | Keep it in R14, as a separate project. |
| D4 | Must one transaction write to several attached databases? It is rejected today, and specification 06.3 allows that until a coordinator exists. | R1 | Approved limit. A transaction can write to only one database. See [Attachments](../Attachments.md). |
