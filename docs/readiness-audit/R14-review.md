# R14 SQL witness review

The [SQL inventory](../SqlConformance.md#acceptance-criteria) maps 85 numbered SQL criteria plus DDL-12a and DDL-12b to success and error or boundary tests. The [query inventory](../QueryConformanceInventory.md) covers RELATIONS and the [type inventory](../TypeFunctionConformanceInventory.md) covers EXTRA. The [preliminary review](F1-preliminary-review.md#review-tasks-and-outcomes) records the outcomes of tasks 5, 7 and 13. Integrated CI passed in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343). The heading register below tracks specification sections beyond the executable examples.

`SqlConformanceTests.Witness` executes both SQL statements in each of SQL-01 through SQL-76 and checks the exact ordered result and exception type. SQL-29 exercises a table-supplied JSON path. `JsonLateralTests.CatalogDocuments` changes the path between rows and checks that both a missing path and rejection of every candidate by `ON` leave one null-extended row. Qualified `j.json`, `j.root` and `j.rowid` become null together. Wildcards omit those virtual fields while retaining same-named input columns in `*`.

SQL-76 checks case-insensitive equality and conflicting comparison policies. `SqlCollationTests.Policies` checks equality, ordering, hashing and invalid combinations. `CollatedComparisonTests.SelectedOperandKeepsCollation` checks propagation through expressions. The [TYPES-14 evidence](../TypeFunctionConformanceInventory.md#acceptance-criteria) covers the wider operator contract.

The acceptance rows give explicit test names for results and errors, with replay and checkpoint witnesses for persistent changes. [Query evidence](../QueryConformanceInventory.md) supplies additional variants. D4 approves one writable database per transaction. Platform and operational gates remain in [engine qualification](EngineQualification.md).

`SqlConformanceScopeTests` checks current headings against the union of executable citations and this review list. It rejects unresolved references and newly untracked headings. A review entry may overlap a new citation while implementation and semantic review are underway.

| Section | Traceability scope |
| --- | --- |
| §05.1 | Contract and verified starting point |
| §05.4 | Literal forms |
| §05.7 | Parsing, binding, and namespaces |
| §05.9 | Batching, cancellation, and diagnostics |
| §05.10 | Acceptance criteria |
| §06.1 | Scope and verified starting point |
| §06.3 | Database attachment and schemas |
| §06.5 | Defaults and generated columns |
| §06.6 | Integrity constraints |
| §06.7 | Indexes |
| §06.8 | ALTER, DROP and dependency handling |
| §06.9 | Views |
| §06.10 | Sequences |
| §06.11 | SQL macros and named types |
| §06.12 | Local acceptance criteria |
| §07.1 | Scope and established behavior |
| §07.2 | Binding and candidate construction |
| §07.6 | Conflict arbitration and replacement |
| §07.7 | Merge matching and action selection |
| §07.8 | Integrity rules and referential actions |
| §07.9 | Returning, counts and observable effects |
| §07.10 | Atomicity, durability and implementation checks |
| §08.1 | Scope and verified starting point |
| §08.3 | Projection, names and selectors |
| §08.6 | Sampling |
| §08.10 | Execution and acceptance constraints |
| §09.1 | Scope and verified starting point |
| §09.4 | Positional joins and ordering |
| §09.5 | ASOF nearest eligible matches |
| §09.8 | PIVOT and UNPIVOT |
| §09.9 | Physical execution and verification obligations |
| §15.1 | Scope and verified baseline |
| §15.4 | General and ordered aggregate catalog |
| §15.5 | Exact statistics and quantiles |
| §15.6 | Approximation, histograms and shape summaries |
| §15.9 | Execution and acceptance criteria |
| §20.1 | Scope and verified foundation |
| §20.2 | Discovery statements |
| §20.4 | Settings lifecycle and administrative commands |
| §20.5 | Storage inspection and resource accounting |
| §20.6 | Diagnostics and logs |
| §20.7 | Command-line shell |
| §20.8 | Backup, recovery, and troubleshooting drills |
| §20.9 | Acceptance criteria |
| §23.1 | Text distance, bits and scalar aliases |
| §23.2 | Collection, enum and aggregate overloads |
| §23.5 | Cross-family acceptance |

## Acceptance criteria review

All 87 rows cite both outcomes. SQLFRONT-01 passes the position check. For `SELECT 1 /*`, `SqlDiagnostic.Start` is 9, the offset of the opening slash. SELECT-07 checks all four results and the multiple-row exception from `SingleOrDefaultAsync`. The specification does not require particular exception wording. OPS-12 has Windows evidence for bounded logging, private bundles and portable faults. F1 needs Linux full-volume and combined Linux and macOS drill results.

### Behavior outside the numbered criteria

- Quoted DDL and DML names are covered by `SqlQuotedIdentifierTests.Queries`, `Changes` and `Rejections`; `SqlQuotedStorageTests.Reopens`, `Copies` and `Exports` cover recovery and transfer.
- Join-view types are covered by `SqlViewJoinDeclarationTests.EmptyJoin`, `RecoveredJoin` and `IncompatibleSharedKeys`. Unknown expression declarations remain explicitly tested in `SqlViewExpressionMetadataTests.UnknownExpressions`.
- Persistent storage inspection is covered by `SqlStorageFormatTests.CheckpointDiagnosticsMatchPhysicalFile` and `SqlOperationCriteriaTests.CheckpointStorageIsInspectable`; views are rejected by `SqlStorageLogicalTests.StorageInfoRejectsView`.
- `SqlInsertOrdinalTests` covers repeated source labels and expressions in positional inserts, including explicit target lists, `RETURNING`, conflicts, CTEs, set operations, join wildcards, sorting and paging, and parameterized and prepared execution. It checks that a source-width mismatch fails even for an empty input. Standalone projections retain their existing duplicate-label validation, also witnessed by `SqlPrimaryProbeTests.InvalidProjection`.
- `SqlRecursiveOrdinalTests` covers explicit recursive headings in positional insertion sources: repeated anchor and step labels, `UNION` and `UNION ALL`, arithmetic, nested and dependent sources, parameters and invalid headings. Standalone recursive and nonrecursive headings retain the same duplicate projection name validation.
