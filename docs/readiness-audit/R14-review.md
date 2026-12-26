# R14 SQL witness review

At `bed4da13`, the [executable inventory](../SqlConformance.md) cites 26 of the 73 level-three headings assigned to the SQL review in chapters 05–09, 15, 20 and 23 of the [specification](../../TechnicalSpecification.md). The following 47 headings lacked direct citations at that revision. A citation shows traceability only. A missing citation can mean that an existing test needs linking, an implementation is incomplete or a heading describes scope rather than a testable behavior.

For each heading, identify the individual behaviors and add paired success and failure cases with expected values, types, state changes and error classes. Include a reopen check for persistent changes. Link cross-cutting acceptance criteria to the relevant executable evidence and record any unresolved decision in [#331](https://github.com/ChrisPulman/ReactiveDB/issues/331). A new citation alone does not establish completeness. Retire a review entry after checking its full scope.

`SqlConformanceScopeTests` checks current headings against the union of executable citations and this review list. It rejects unresolved references and newly untracked headings. A review entry may overlap a new citation while implementation and semantic review are underway.

| Section | Scope to review |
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

At `895314cb2`, all 85 numbered SQL criteria are mapped in the [criteria table](../SqlConformance.md#acceptance-criteria). DDL-12a and DDL-12b have their own rows, so the table has 87 rows. In 67 rows every clause has a test. The other 20 rows name the work that remains. The section entries above stay open, because a criterion does not cover all the text in its section.

### Gaps and their tasks

The review found these gaps. [NodeTasks.md](NodeTasks.md) now lists each one in the acceptance of the task in the last column.

| Gap | Criteria | Current behavior | Task |
| --- | --- | --- | --- |
| G1 | SQLFRONT-05 | Resolved. Separators between digits are accepted in every process culture. A misplaced separator reports `SQL_LEX_NUMBER` at its position. | S2 |
| G2 | SQLFRONT-10 | Resolved. An ambiguous column reports `SQL_BIND_AMBIGUOUS` and lists the qualified candidates. | S2 |
| G3 | SQLFRONT-11, 13 and 14 | Resolved. `ExecuteScriptAsync` checks the syntax of the whole script first and returns ordered results. Transactions stay open across calls. | S3 |
| G4 | AGGREGATE-08 and 10 | A window in a grouped query fails with `Apply windows to grouped results through a derived table.` The derived-table form works. `SqlWindowFrameTests.RejectsInvalidWindow` must change with the fix. | S5 |
| G5 | AGGREGATE-10 | Approximate aggregates have fixed-input accuracy tests, but no seeded distribution or merge-order tests. No merge operation was found. | V4 |
| G6 | OPS-04 | `table_oid` is a position in the sorted catalog. A table that is dropped and created again gets the same value. | S10 |

### Defect for S5

DDL-12b fails for a caller column that has the name of an inner variable. After `CREATE MACRO m(items, y) AS [x + y FOR x IN items]`, the query `SELECT m([1,2], x) FROM (VALUES (10)) q(x)` returns `[2,4]`. The correct result is `[11,12]`. The qualified argument `q.x` gives the correct result. S5 lists DDL-12b in its acceptance.

### Behavior outside the numbered criteria

- A projection that repeats an unaliased expression fails with `Duplicate projection column.` This includes `INSERT INTO t SELECT i, i FROM range(2) r(i)`, which §07.2 maps by position.
- `CREATE TABLE "o k" (i INTEGER)` fails. Quoted names in table definitions do not accept spaces or quote characters.
- `DESCRIBE` returns a null type for a computed column such as `id + 1`.
- `PRAGMA storage_info` reports `persistent = false` and no block location, also after a checkpoint.
