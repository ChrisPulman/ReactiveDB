# SQL conformance inventory (R14)

The source is [TechnicalSpecification.md](../TechnicalSpecification.md), R14 in §25.4. The table covers statement syntax and observable binding, schema, result, effect and diagnostic behavior from chapters 05–09, 15, 20 and 23. It also includes SQL transaction control (§03.3, §03.9) and the correlated JSON follow-up from [#331](https://github.com/ChrisPulman/ReactiveDB/issues/331) (§09.3, §14.7).

The unit of inventory is a grammar or binding feature, not every function overload or execution path. Numerical accuracy and individual type/function catalogs belong to R15; physical plans and storage guarantees belong to their corresponding blockers. These boundaries do not exclude SQL-facing grammar or observable transaction and catalog behavior. The 87 acceptance rows below map all 85 numbered SQL criteria and the two DDL-12 extensions to success and error evidence. The executable SQL table is a representative subset. Cross-platform qualification is tracked separately from implemented SQL behavior. "None" in the last column means that the named tests pass. It does not mean that every form in the specification is accepted. The [preliminary review](readiness-audit/F1-preliminary-review.md#remaining-tasks) lists the known gaps.

## Executable entries

`SqlConformanceTests` reads this table as an embedded resource and runs both SQL columns for every entry. Each case starts with a fresh database containing `items(id INTEGER PRIMARY KEY, qty INTEGER)` and rows `(1,10),(2,20)`. Expected results are exact ordered values in the single `v` projection, with `NULL` denoting SQL null. An arrow `=>` separates a write batch from its read-back query; `BIND 21:` supplies a positional value to the prepared query. The final column is the expected exception type, not a match against diagnostic prose.

| ID | Specification | Semantic SQL | Expected `v` | Rejected SQL | Error |
| --- | --- | --- | --- | --- | --- |
| SQL-01 | §05.2 Nested comments | `SELECT/* outer /* inner */ tail */ 1 AS v` | `1` | `SELECT 1 /*` | `FormatException` |
| SQL-02 | §05.3 Quoted derived column names | `SELECT "a.b" AS v FROM (VALUES (2)) q("a.b")` | `2` | `SELECT "a.b" AS v FROM (VALUES (2,3)) q("a.b","A.B")` | `FormatException` |
| SQL-03 | §05.5 Operator precedence | `SELECT 1+2*3 AS v` | `7` | `SELECT 1 + AS v` | `FormatException` |
| SQL-04 | §05.6 Three-valued logic | `SELECT 2 IN (1,NULL) AS v` | `NULL` | `SELECT 2 IN (1,) AS v` | `FormatException` |
| SQL-05 | §05.8 Parameter binding | `BIND 21: SELECT $1+$1 AS v` | `42` | `SELECT $1 AS v` | `FormatException` |
| SQL-06 | §06.2 Catalog lookup | `SELECT qty AS v FROM items WHERE id=2` | `20` | `SELECT qty AS v FROM absent` | `KeyNotFoundException` |
| SQL-07 | §06.4 Column constraint binding | `CREATE TABLE inventory (id INTEGER PRIMARY KEY); INSERT INTO inventory VALUES (7) => SELECT id AS v FROM inventory` | `7` | `CREATE TABLE duplicate (id INTEGER, ID BIGINT)` | `FormatException` |
| SQL-08 | §07.3 Source-driven insertion | `INSERT INTO items SELECT 3,30 RETURNING qty AS v` | `30` | `INSERT INTO items SELECT 4,40,400 RETURNING qty AS v` | `FormatException` |
| SQL-09 | §07.4 Update and row images | `UPDATE items SET qty=qty+5 WHERE id=2 RETURNING qty AS v` | `25` | `UPDATE items SET missing=5 RETURNING qty AS v` | `FormatException` |
| SQL-10 | §07.5 Delete and row images | `DELETE FROM items WHERE id=1 RETURNING qty AS v` | `10` | `DELETE FROM items WHERE id=1 RETURNING missing AS v` | `ArgumentException` |
| SQL-11 | §08.2 FROM-first queries | `FROM items SELECT qty AS v WHERE id=1` | `10` | `FROM items SELECT qty AS v WHERE` | `FormatException` |
| SQL-12 | §08.4 DISTINCT | `SELECT DISTINCT x AS v FROM (VALUES (1),(NULL),(1)) t(x) ORDER BY v NULLS LAST` | `1,NULL` | `SELECT DISTINCT FROM items` | `ArgumentException` |
| SQL-13 | §08.5 FETCH WITH TIES | `SELECT x AS v FROM (VALUES (1),(1),(2)) t(x) ORDER BY x FETCH FIRST 1 ROW WITH TIES` | `1,1` | `SELECT x AS v FROM (VALUES (1)) t(x) FETCH FIRST 1 ROW WITH TIES` | `FormatException` |
| SQL-14 | §08.7 Scalar subquery cardinality | `SELECT (SELECT qty FROM items WHERE id=1) AS v` | `10` | `SELECT (SELECT qty FROM items) AS v` | `InvalidOperationException` |
| SQL-15 | §08.8 CTE scope and aliases | `WITH q(n) AS (SELECT qty FROM items WHERE id=1) SELECT n AS v FROM q` | `10` | `WITH q(x,y) AS (SELECT qty FROM items) SELECT x AS v FROM q` | `FormatException` |
| SQL-16 | §08.9 Recursive CTE | `WITH RECURSIVE q(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM q WHERE n<3) SELECT n AS v FROM q ORDER BY n` | `1,2,3` | `WITH RECURSIVE q(n) AS (SELECT 1 UNION ALL SELECT n+1,n FROM q) SELECT n AS v FROM q` | `FormatException` |
| SQL-17 | §09.2 LEFT JOIN and name resolution | `SELECT b.qty AS v FROM (VALUES (1),(3)) a(id) LEFT JOIN items b ON a.id=b.id ORDER BY a.id` | `10,NULL` | `SELECT id AS v FROM (VALUES (1)) a(id) JOIN items b ON a.id=b.id` | `ArgumentException` |
| SQL-18 | §09.3 Lateral range | `SELECT g.i AS v FROM items t CROSS JOIN LATERAL range(t.id-1) g(i)` | `0` | `SELECT g.i AS v FROM items t CROSS JOIN range(t.absent) g(i)` | `ArgumentException` |
| SQL-19 | §09.6 WITH ORDINALITY | `SELECT p AS v FROM range(2) WITH ORDINALITY t(i,p) ORDER BY p` | `1,2` | `SELECT i AS v FROM range(2) WITH ORDINALITY t(i,i)` | `FormatException` |
| SQL-20 | §09.7 Set operations | `SELECT 2 AS v UNION SELECT 2 UNION SELECT 1 ORDER BY v` | `1,2` | `SELECT 1 AS v UNION SELECT 1,2` | `FormatException` |
| SQL-21 | §15.2 Grouping and HAVING | `SELECT sum(qty) AS v FROM items GROUP BY id HAVING sum(qty)>10` | `20` | `SELECT missing,sum(qty) AS v FROM items GROUP BY missing` | `ArgumentException` |
| SQL-22 | §15.3 Aggregate filters | `SELECT count(*) FILTER (WHERE qty>10) AS v FROM items` | `1` | `SELECT count(*) FILTER (WHERE) AS v FROM items` | `FormatException` |
| SQL-23 | §15.7 Named windows | `SELECT row_number() OVER w AS v FROM items WINDOW w AS (ORDER BY qty) ORDER BY v` | `1,2` | `SELECT row_number() OVER absent AS v FROM items` | `FormatException` |
| SQL-24 | §15.8 Window frame bounds | `SELECT sum(qty) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS v FROM items ORDER BY id` | `10,30` | `SELECT sum(qty) OVER (ORDER BY id ROWS BETWEEN UNBOUNDED FOLLOWING AND CURRENT ROW) AS v FROM items` | `FormatException` |
| SQL-25 | §20.3 Catalog metadata | `SELECT table_name AS v FROM information_schema.tables WHERE table_name='items'` | `items` | `SHOW TABLES FROM missing` | `KeyNotFoundException` |
| SQL-26 | §23.4 Indirect table lookup | `SELECT qty AS v FROM query_table('items') ORDER BY id` | `10,20` | `SELECT qty AS v FROM query_table('absent')` | `KeyNotFoundException` |
| SQL-27 | §03.3 Transaction framing | `BEGIN; INSERT INTO items VALUES (3,30); ABORT => SELECT id AS v FROM items ORDER BY id` | `1,2` | `BEGIN; BEGIN; COMMIT => SELECT id AS v FROM items` | `ArgumentException` |
| SQL-28 | §03.9 Transaction savepoints | `BEGIN; SAVEPOINT s; DELETE FROM items; ROLLBACK TO SAVEPOINT s; RELEASE SAVEPOINT s; COMMIT => SELECT id AS v FROM items ORDER BY id` | `1,2` | `BEGIN; SAVEPOINT s; RELEASE SAVEPOINT s; ROLLBACK TO s; COMMIT => SELECT id AS v FROM items` | `ArgumentException` |
| SQL-29 | §09.3, §14.7 Correlated JSON paths | `CREATE TABLE docs (body VARCHAR, path VARCHAR); INSERT INTO docs VALUES ('{"a":1}','$.a') => SELECT j.value AS v FROM docs d, json_tree(d.body,d.path) j` | `1` | `SELECT j.value AS v FROM items i CROSS JOIN json_each(i.qty) j` | `FormatException` |
| SQL-30 | §06.3 Schemas and qualified names | `CREATE SCHEMA reporting; CREATE TABLE reporting.t (i INTEGER); INSERT INTO reporting.t VALUES (7) => SELECT i AS v FROM reporting.t` | `7` | `SELECT i AS v FROM missing.t` | `KeyNotFoundException` |
| SQL-31 | §06.3 Schema removal | `CREATE SCHEMA s; CREATE TABLE s.t (i INTEGER); DROP SCHEMA s CASCADE => SELECT count(*) AS v FROM information_schema.schemata WHERE schema_name = 's'` | `0` | `CREATE SCHEMA r; CREATE TABLE r.t (i INTEGER); DROP SCHEMA r RESTRICT => SELECT 1 AS v` | `InvalidOperationException` |
| SQL-32 | §06.2 Search path | `CREATE SCHEMA s; CREATE TABLE s.t (i INTEGER); INSERT INTO s.t VALUES (5); SET search_path = 's,main' => SELECT i AS v FROM t` | `5` | `SET search_path = 'missing' => SELECT 1 AS v` | `KeyNotFoundException` |
| SQL-33 | §06.2 USE and creation placement | `CREATE SCHEMA s; USE s; CREATE TABLE u (i INTEGER) => SELECT table_schema AS v FROM information_schema.tables WHERE table_name = 'u'` | `s` | `USE missing => SELECT 1 AS v` | `KeyNotFoundException` |
| SQL-34 | §06.4 Temporary shadowing | `CREATE TEMP TABLE items (id INTEGER); INSERT INTO items VALUES (9) => SELECT id AS v FROM items` | `9` | `CREATE TEMP TABLE x (i INTEGER); CREATE VIEW w AS SELECT i FROM x => SELECT 1 AS v` | `InvalidOperationException` |
| SQL-35 | §06.11 Scalar macros | `CREATE MACRO twice(x) AS x + x => SELECT twice(3) AS v` | `6` | `SELECT twice(1, 2) AS v` | `FormatException` |
| SQL-36 | §06.11 Table macros | `CREATE MACRO rows_after(n) AS TABLE SELECT i FROM range(5) AS r(i) WHERE i > n => SELECT i AS v FROM rows_after(2) ORDER BY i` | `3,4` | `SELECT rows_after(2) AS v` | `FormatException` |
| SQL-37 | §06.8 Macro removal | `CREATE MACRO one() AS 1; DROP MACRO one; CREATE MACRO one() AS 2 => SELECT one() AS v` | `2` | `DROP MACRO missing => SELECT 1 AS v` | `KeyNotFoundException` |
| SQL-38 | §08.3 Projection selectors | `SELECT * EXCLUDE id RENAME qty AS v FROM items WHERE id=1` | `10` | `SELECT * REPLACE (1 AS unknown) FROM items` | `ArgumentException` |
| SQL-39 | §08.6 Sampling | `SELECT count(*) AS v FROM range(10) r(i) TABLESAMPLE (100 PERCENT)` | `10` | `SELECT i AS v FROM range(10) r(i) USING SAMPLE 101%` | `FormatException` |
| SQL-40 | §09.4 Positional join | `SELECT b.y AS v FROM range(2) a(x) POSITIONAL JOIN range(1) b(y) ORDER BY a.x` | `0,NULL` | `SELECT b.y AS v FROM range(2) a(x) POSITIONAL JOIN` | `FormatException` |
| SQL-41 | §09.5 ASOF join | `SELECT b.y AS v FROM range(2) a(x) ASOF LEFT JOIN range(1) b(y) ON x > y ORDER BY x` | `NULL,0` | `SELECT b.y AS v FROM range(2) a(x) ASOF JOIN range(2) b(y) ON x = y` | `FormatException` |
| SQL-42 | §09.8 Pivot | `WITH p AS (PIVOT (VALUES ('a',2),('b',3)) t(k,n) ON k IN ('a','b') USING SUM(n)) SELECT a AS v FROM p` | `2` | `PIVOT range(1) t(i) ON i IN (1,1)` | `FormatException` |
| SQL-43 | §09.8 Unpivot | `SELECT amount AS v FROM (UNPIVOT (VALUES (1,NULL,3)) t(id,a,b) ON a,b INTO NAME metric VALUE amount) u ORDER BY metric` | `3` | `UNPIVOT (VALUES (1,2)) t(a,b) ON` | `FormatException` |
| SQL-44 | §08.7 Quantified subquery | `SELECT id AS v FROM items WHERE qty > ALL (SELECT qty FROM items WHERE id=1) ORDER BY id` | `2` | `SELECT 1 = ANY (SELECT 1,2) AS v` | `FormatException` |
| SQL-45 | §15.8 ROWS shorthand | `SELECT sum(i) OVER (ORDER BY i ROWS 1 PRECEDING) AS v FROM range(4) t(i) ORDER BY i` | `0,1,3,5` | `SELECT sum(i) OVER (ORDER BY i ROWS BETWEEN -1 PRECEDING AND CURRENT ROW) AS v FROM range(3) t(i)` | `FormatException` |
| SQL-46 | §15.8 Following frame | `SELECT count(*) OVER (ORDER BY i ROWS BETWEEN 1 FOLLOWING AND 2 FOLLOWING) AS v FROM range(3) t(i) ORDER BY i` | `2,1,0` | `SELECT sum(i) OVER (ORDER BY i ROWS BETWEEN 1 FOLLOWING AND 1 PRECEDING) AS v FROM range(3) t(i)` | `FormatException` |
| SQL-47 | §15.8 RANGE peer frame | `SELECT count(*) OVER (ORDER BY k RANGE BETWEEN CURRENT ROW AND CURRENT ROW) AS v FROM (VALUES (1,1),(2,1),(3,2)) t(id,k) ORDER BY id` | `2,2,1` | `SELECT sum(i) OVER (ORDER BY i ROWS BETWEEN CURRENT ROW AND UNBOUNDED PRECEDING) AS v FROM range(3) t(i)` | `FormatException` |
| SQL-48 | §15.8 Frame exclusion | `SELECT count(*) OVER (ORDER BY i ROWS BETWEEN CURRENT ROW AND CURRENT ROW EXCLUDE CURRENT ROW) AS v FROM range(2) t(i) ORDER BY i` | `0,0` | `SELECT sum(i) OVER (ORDER BY i ROWS 1 PRECEDING EXCLUDE ROW) AS v FROM range(2) t(i)` | `FormatException` |
| SQL-49 | §15.8 Peer exclusion | `SELECT sum(id) OVER (ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE GROUP) AS v FROM (VALUES (1,1),(2,1),(3,2)) t(id,k) ORDER BY id` | `3,3,3` | `SELECT sum(i) OVER (ORDER BY i ROWS 1 PRECEDING EXCLUDE GROUP TIES) AS v FROM range(2) t(i)` | `FormatException` |
| SQL-50 | §15.3 Distinct aggregate | `SELECT count(DISTINCT x) AS v FROM (VALUES (1),(1),(2),(NULL)) t(x)` | `2` | `SELECT count(DISTINCT *) AS v FROM items` | `FormatException` |
| SQL-51 | §15.3 Filtered aggregate | `SELECT sum(qty) FILTER (WHERE id=2) AS v FROM items` | `20` | `SELECT sum(qty) FILTER (WHERE) AS v FROM items` | `FormatException` |
| SQL-52 | §08.9 Recursive UNION deduplication | `WITH RECURSIVE t(n) AS (VALUES (1),(1) UNION SELECT n+1 FROM t WHERE n<3) SELECT n AS v FROM t ORDER BY n` | `1,2,3` | `WITH RECURSIVE t(n) AS (SELECT n FROM t) SELECT n AS v FROM t` | `FormatException` |
| SQL-53 | §08.9 Recursive UNION ALL multiplicity | `WITH RECURSIVE t(n) AS (VALUES (1),(1) UNION ALL SELECT n+1 FROM t WHERE n<3) SELECT n AS v FROM t ORDER BY n` | `1,1,2,2,3,3` | `WITH RECURSIVE t(n) AS (SELECT 1 EXCEPT SELECT n FROM t) SELECT n AS v FROM t` | `FormatException` |
| SQL-54 | §08.9 Recursive state columns | `WITH RECURSIVE t(n,total) AS (SELECT 1,1 UNION ALL SELECT n+1,total+n+1 FROM t WHERE n<4) SELECT max(total) AS v FROM t` | `10` | `WITH RECURSIVE t(n) AS (SELECT 1 UNION SELECT n,n AS other FROM t) SELECT n AS v FROM t` | `FormatException` |
| SQL-55 | §20.4 Queryable database sequence | `SELECT seq AS v FROM pragma_database_list()` | `0` | `SELECT missing AS v FROM pragma_database_list()` | `ArgumentException` |
| SQL-56 | §20.4 Queryable primary database | `SELECT name AS v FROM pragma_database_list()` | `reactivedb` | `SELECT database_name AS v FROM pragma_database_list()` | `ArgumentException` |
| SQL-57 | §20.4 In-memory database file | `SELECT file AS v FROM pragma_database_list()` | `NULL` | `SELECT path AS v FROM pragma_database_list()` | `ArgumentException` |
| SQL-58 | §20.4 Queryable main tables | `SELECT name AS v FROM pragma_show_tables() ORDER BY name` | `items` | `SELECT table_name AS v FROM pragma_show_tables()` | `ArgumentException` |
| SQL-59 | §20.4 Expanded table catalog | `SELECT database AS v FROM pragma_show_tables_expanded() WHERE name='items'` | `reactivedb` | `SELECT database_name AS v FROM pragma_show_tables_expanded()` | `ArgumentException` |
| SQL-60 | §20.4 Expanded table schema | `SELECT schema AS v FROM pragma_show_tables_expanded() WHERE name='items'` | `main` | `SELECT table_schema AS v FROM pragma_show_tables_expanded()` | `ArgumentException` |
| SQL-61 | §20.4 Expanded table name | `SELECT name AS v FROM pragma_show_tables_expanded() WHERE name='items'` | `items` | `SELECT table_name AS v FROM pragma_show_tables_expanded()` | `ArgumentException` |
| SQL-62 | §15.8 Row-dependent bounds | `SELECT sum(qty) OVER (ORDER BY id ROWS id PRECEDING) AS v FROM items ORDER BY id` | `10,30` | `SELECT sum(qty) OVER (ORDER BY id ROWS (id-3) PRECEDING) AS v FROM items` | `FormatException` |
| SQL-63 | §15.8 Peer-dependent bounds | `SELECT count(*) OVER (ORDER BY id GROUPS BETWEEN CURRENT ROW AND id FOLLOWING) AS v FROM items ORDER BY id` | `2,1` | `SELECT count(*) OVER (ORDER BY id GROUPS 1.5 PRECEDING) AS v FROM items` | `FormatException` |
| SQL-64 | §15.8 Numeric distance | `SELECT count(*) OVER (ORDER BY id RANGE 0.5 PRECEDING) AS v FROM items ORDER BY id` | `1,1` | `SELECT count(*) OVER (ORDER BY id, qty RANGE qty PRECEDING) AS v FROM items` | `FormatException` |
| SQL-65 | §09.3 List table ordinality | `SELECT u.n AS v FROM unnest([10,20,30]) WITH ORDINALITY AS u(v,n) WHERE u.v=20` | `2` | `SELECT u.v AS v FROM unnest([10,20]) WITH ORDINALITY AS u(v,n,extra)` | `FormatException` |
| SQL-66 | §09.3 List table subscripts | `SELECT s.i AS v FROM generate_subscripts([10,20,30],1) AS s(i) WHERE s.i=2` | `2` | `SELECT s.i AS v FROM generate_subscripts([10,20],2) AS s(i)` | `FormatException` |
| SQL-67 | §15.7 Ordered row number | `SELECT row_number(ORDER BY qty DESC) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `1,1` | `SELECT row_number(id ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-68 | §15.7 Ordered rank | `SELECT rank(ORDER BY qty) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `1,2` | `SELECT rank(id ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-69 | §15.7 Ordered percent rank | `SELECT percent_rank(ORDER BY qty) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `0,1` | `SELECT percent_rank(id ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-70 | §15.7 Ordered cumulative distribution | `SELECT cume_dist(ORDER BY qty DESC) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `1,0.5` | `SELECT cume_dist(id ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-71 | §15.7 Ordered buckets | `SELECT ntile(2 ORDER BY qty DESC) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `1,1` | `SELECT ntile(ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-72 | §15.7 Ordered lag | `SELECT lag(qty ORDER BY qty) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `NULL,10` | `SELECT lag(qty,-1 ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-73 | §15.7 Ordered lead | `SELECT lead(qty ORDER BY qty DESC) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS v FROM items ORDER BY id` | `NULL,10` | `SELECT lead(ORDER BY qty) OVER (ORDER BY id) AS v FROM items` | `FormatException` |
| SQL-74 | §09.3 Repeated inputs | `SELECT r.x AS v FROM items t, repeat(t.qty,t.id) r(x) ORDER BY t.id` | `10,20,20` | `SELECT x AS v FROM repeat(42,-1) r(x)` | `FormatException` |
| SQL-75 | §09.3 Source ordinality | `SELECT p AS v FROM repeat('a',3) WITH ORDINALITY r(x,p) WHERE p>1 ORDER BY p` | `2,3` | `SELECT p AS v FROM repeat('a',1) WITH ORDINALITY r(p,p)` | `FormatException` |

Focused scenarios complement the table. `SqlBatchTests` checks transaction framing, retained savepoints, nested release, error atomicity and reopened journal effects. `SqlLateralSeriesTests` checks dependent integral bounds and ordinalities, multiplicity, invalid types, forward references and left null extension. `SqlLiteralConcatenationTests` covers newline-separated quoted segments, comment boundaries and same-line rejection. `SqlTemporalLateralTests` covers per-row calendar series. `JsonLateralTests.CatalogDocuments` verifies per-row path evaluation, `ON` rejection, empty traversal, virtual fields and wildcard behavior when preceding inputs use the same names.

`SqlAttachmentDatabaseListingTests`, `SqlAttachmentAllTablesTests` and
`SqlAttachmentScopedListingTests` cover attached database and relation discovery,
including quoted scopes. `SqlAttachmentDescribeViewTests` covers qualified
view descriptions. `SHOW`, `DESC` and `DESCRIBE` bind qualified relation names
and retain quoted identifier boundaries. These supplement SQL-25; they are not
additional executable table entries. See [attached catalog discovery](Attachments.md#discover-attached-catalogs)
for scope and precedence rules.

`SqlMacroSchemaPathTests` covers scalar macro lookup by search-path order,
qualified calls, creation in the first path schema and reset to `main`. A
temporary macro takes precedence for an unqualified call; a qualified call
selects the named schema.
`SqlMacroSchemaMetadataTests` checks same-name macros and overloads in
`reactivedb_functions()`, temporary schema attribution and removal after schema
cascade. These scenarios supplement SQL-35 to SQL-37; they are not additional
rows in the executable inventory table.

[Prepared statements](sql-prepared-statements.md) and [session variables](sql-session-variables.md) have stateful tests in `SqlPreparedStatementTests` and `SqlSessionVariableTests`. They cover parameter binding, handle isolation, staged queries, deallocation and file reopen.

## Acceptance criteria

This table maps the 85 numbered criteria in §05.10, §06.12, §07, §08, §15.9 and §20.9 of the specification. DDL-12a and DDL-12b extend DDL-12. The test names are `Class.Method` in `tests/ReactiveDB.Tests`. `SqlConformanceScopeTests.InventoryMapsAcceptanceCriteria` compares the identifiers with the specification.

Each row names success and error or boundary tests. The last column identifies outstanding checks in the [R14 review](readiness-audit/R14-review.md#acceptance-criteria-review).

| Criterion | Success evidence | Error or boundary evidence | Remaining work |
| --- | --- | --- | --- |
| SQLFRONT-01 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlCommentsTests.UnterminatedBlockCommentReportsOpeningDelimiter` | None |
| SQLFRONT-02 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlAdjacentBatchTests.Mutations_AdjacentLiterals_PreserveTextAndStatementBoundaries` | `SqlQueryCriteriaTests.RejectsInvalidQuery` | None |
| SQLFRONT-03 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlExtendedLiteralTests.EscapeValue` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlExtendedLiteralTests.MalformedLiteral` | None |
| SQLFRONT-04 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlAdjacentLiteralTests.NewlineSeparatedSegmentsConcatenate` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlAdjacentCommentTests.RejectsSameLineGaps` | None |
| SQLFRONT-05 | `SqlNumericSeparatorsTests.EvaluatesNumbers`, `SqlDiagnosticTests.DigitSeparatorsRespectCulture` | `SqlNumericSeparatorsTests.RejectsInvalidSeparators` | None |
| SQLFRONT-06 | `SqlQueryCriteriaTests.ReturnsExpectedNames` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlQuotedProjectionAliasTests.MalformedAliasesAreRejected` | None |
| SQLFRONT-07 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.RejectsInvalidQuery` | None |
| SQLFRONT-08 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlLogicTests.InvalidConditions` | None |
| SQLFRONT-09 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.RejectsInvalidQuery` | None |
| SQLFRONT-10 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlJoinAmbiguityTests.ProjectionListsQualifiedCandidates` | `SqlJoinAmbiguityTests.PredicateListsQualifiedCandidates`, `SqlJoinChainNameTests.AmbiguousColumnsRequireQualification` | None |
| SQLFRONT-11 | `SqlConnectionScriptTests.PreparedLifecycle`, `SqlConnectionScriptTests.PreparedMutationAndCte` | `SqlConnectionScriptTests.PreparedLifecycle`, `SqlConnectionScriptTests.BindingFailureKeepsFrame` | None |
| SQLFRONT-12 | `SqlSessionCriteriaTests.BoundTextIsNotExecuted`, `SqlParametersTests.TypedValuesAndWrites` | `SqlParametersTests.RejectsInvalidBindings` | None |
| SQLFRONT-13 | `SqlConnectionScriptTests.VariableReset` | `SqlConnectionScriptTests.VariableReset`, `SqlConnectionScriptTests.ParseBeforeEffects` | None |
| SQLFRONT-14 | `SqlConnectionScriptTests.OrderedQueries`, `SqlConnectionScriptTests.SequentialBinding` | `SqlConnectionScriptTests.ParseBeforeEffects`, `SqlConnectionScriptTests.AtomicBatchPreflight` | None |
| SQLFRONT-15 | `SqlDiagnosticTests.SyntaxSpanUsesOriginalText` | `SqlDiagnosticTests.PreparedSyntaxKeepsOriginalOffset`, `SqlDiagnosticTests.BatchCountsNonemptyStatements` | None |
| SQLFRONT-16 | `SqlDiagnosticTests.LimitKeepsSessionUsable` | `SqlDiagnosticTests.ParserBudgetsRemainIndependent`, `SqlSessionCriteriaTests.NestingLimitKeepsSessionUsable` | None |
| SQLFRONT-17 | `SqlSessionCriteriaTests.ConcurrentExecutionsKeepArguments`, `SqlPreparedStatementTests.ConcurrentArguments` | `SqlSessionCriteriaTests.ConcurrentExecutionsKeepArguments`, `SqlPreparedStatementTests.PreparedReturning` | None |
| DDL-01 | `SqlQuotedIdentifierTests.Changes`, `SqlQuotedStorageTests.Reopens`, `SqlSchemaTests.Reads`, `SqlSchemaTests.Resolves`, `SqlSchemaTests.SchemasSurviveReopen` | `SqlSchemaTests.Rejects` | None |
| DDL-02 | `SqlDefinitionCriteriaTests.CopiedTableHasNoDefault`, `SqlDeclarationTests.CopyEmptySchema` | `SqlDefinitionCriteriaTests.CopiedTableHasNoDefault`, `SqlDeclarationTests.CreateFromQuery` | None |
| DDL-03 | `ConnectionTemporaryTests.DiscoveryIsScopedToTheConnection`, `ConnectionTemporaryTests.RollbackAndSavepointRestoreSessionState`, `SqlTemporaryTests.Reads`, `SqlTemporaryTests.TemporaryTablesAreNotPersisted` | `SqlTemporaryTests.Rejects` | None |
| DDL-04 | `SqlCheckTests.ConstraintsAndNulls`, `SqlCreateJournalTests.ConstraintRecovery` | `SqlCheckTests.ConstraintsAndNulls`, `SqlCheckTests.FailedBatchAndUpdateRollBack` | None |
| DDL-05 | `SqlDefinitionCriteriaTests.RebuiltCompositeIndexSurvivesReopen`, `SqlUniqueTests.CompositeUnique` | `SqlDefinitionCriteriaTests.RebuiltCompositeIndexSurvivesReopen`, `SqlUniqueTests.CompositeUnique` | None |
| DDL-06 | `SqlDefinitionCriteriaTests.ChildSucceedsAfterParent`, `SqlForeignFileTests.ForeignKeysSurviveReplayCheckpointAndDrops` | `SqlDefinitionCriteriaTests.ChildSucceedsAfterParent`, `SqlForeignKeyTests.ParentMutationsRespectReferences` | None |
| DDL-07 | `SqlDefinitionCriteriaTests.FailedConversionKeepsColumn`, `SqlAlterTests.ChangeTypeUsingExpression` | `SqlDefinitionCriteriaTests.FailedConversionKeepsColumn`, `SqlAlterBindingTests.InvalidChange` | None |
| DDL-08 | `SqlGenerationBindingTests.ValidatesVirtualDeclarations`, `SqlGenerationBindingTests.OrdersForwardDependenciesAsync`, `SqlGeneratedMutationTests.ReplacementRecomputesReturning`, `SqlGeneratedStorageTests.RecoverAsync` | `SqlGenerationBindingTests.RejectsCycleAndUnknownFieldAsync`, `SqlGenerationBindingTests.RejectsInvalidExpressionAsync`, `SqlGeneratedMutationTests.GeneratedTargetsFailWithoutChanges` | None |
| DDL-09 | `SqlIndexTests.FailedUniqueBuildCanBeRetried` | `SqlIndexTests.FailedUniqueBuildCanBeRetried` | None |
| DDL-10 | `SqlViewSourceTests.CascadingColumnPreservesUnrelatedViews`, `SqlDropRecoveryTests.CascadePublishesOnceAndRetainedSnapshotRemainsReadable`, `SqlDropRecoveryTests.CascadeSurvivesJournalAndCheckpoint`, `SqlDropRecoveryTests.ConnectionRollbackRestoresCascadeAcrossCalls`, `SqlDropDependencyTests.CascadeDetachesOnlyIncomingKeys` | `SqlViewSourceTests.RestrictedColumnPreservesViews`, `SqlDropRecoveryTests.RestrictPreservesDependenciesAndVersion`, `SqlDropDependencyTests.RejectsInvalidDrop` | None |
| DDL-11 | `SqlDefinitionCriteriaTests.BoundedSequenceWraps`, `SqlSequenceOptionsTests.Bounds` | `SqlDefinitionCriteriaTests.BoundedSequenceWraps`, `SqlDefinitionCriteriaTests.ReadOnlyAttachmentKeepsState` | None |
| DDL-12 | `SqlMacroTests.Reads`, `SqlMacroTests.MacrosSurviveReopen` | `SqlMacroTests.Rejects`, `SqlMacroExpansionGuardTests.RejectsIndirectCycles` | None |
| DDL-12a | `SqlMacroTypedDefaultTests.BindsTypedDefaultsAndOverloads`, `SqlMacroOverloadTests.SelectsOverload`, `SqlMacroTemporaryTests.UnqualifiedDropRemovesVisibleDefinition`, `SqlDefinitionCriteriaTests.SnapshotsKeepMacroDefinitions`, `SqlMacroDurableScopeTests.RecoveryRetainsPersistentScope` | `SqlMacroTypedErrorTests.RejectsInvalidConversions`, `SqlMacroDeclarationErrorTests.RejectsMalformedDeclarations` | None |
| DDL-12b | `SqlMacroComprehensionTests.CallerColumnSurvivesComprehension`, `SqlMacroComprehensionTests.CallerBindingsSurviveExpansion`, `SqlMacroComprehensionTests.SubqueryCallerScope`, `SqlMacroLambdaTests.NestedLambdasEvaluate` | `SqlMacroComprehensionTests.RejectsMissingCallerColumn`, `SqlMacroComprehensionTests.SubstitutionRespectsScopes` | None |
| DDL-13 | `SqlNamedTypeStorageTests.EnumRecoveryAsync`, `SqlNamedTypeUsageTests.EnumOrderAndConversion`, `SqlNamedTypeUsageTests.AliasAndStructuralAssignments`, `SqlNamedTypeTransferTests.RoundTripsNamedScalars` | `SqlNamedTypeSyntaxTests.Rejects`, `SqlNamedTypeDropTests.RestrictPreservesNestedDependents`, `SqlNamedTypeStorageTests.RejectMalformedTypeAsync` | None |
| DDL-14 | `SqlDefinitionCriteriaTests.CorruptAttachmentLeavesOthersUsable`, `SqlAttachmentFileTests.WritableSqlAttachmentPersistsAfterDetach` | `SqlDefinitionCriteriaTests.CorruptAttachmentLeavesOthersUsable`, `SqlAttachmentRoutingTests.FailedFileOpenLeavesAliasFree` | None |
| DDL-15 | `SqlDefinitionCancellationTests.CancellationBeforePublicationKeepsCatalog` | `SqlDefinitionCancellationTests.CancellationBeforePublicationKeepsCatalog`, `SqlDefinitionCancellationTests.CancellationDuringDefinitionIsAtomic`, `SqlDefinitionCancellationTests.CopyStopsAtCancelledRow` | None |
| DML-01 | `SqlInsertDefaultTests.PerFieldDefaults` | `SqlInsertDefaultTests.DefaultRequiresAnInsertTarget`, `SqlInsertDefaultTests.FailedInsertRestoresGeneratedValues` | None |
| DML-02 | `SqlMutationCriteriaTests.StoresExpectedRows` | `SqlMutationCriteriaTests.FailedStatementKeepsSnapshot` | None |
| DML-03 | `SqlMutationCriteriaTests.StoresExpectedRows` | `SqlMutationCriteriaTests.FailedStatementKeepsSnapshot` | None |
| DML-04 | `SqlUpdateFromTests.AliasesAndSimultaneousAssignments` | `SqlUpdateFromTests.ConstraintFailureLeavesPriorRowsIntact` | None |
| DML-05 | `SqlMutationCriteriaTests.UpdateUsesAlteredDefault`, `SqlUpdateDefaultTests.UpdateGeneratedDefaultForMatchingRows` | `SqlMutationCriteriaTests.FailedStatementKeepsSnapshot` | None |
| DML-06 | `SqlDeleteUsingTests.AliasedReturningAndDuplicateSource`, `SqlCompoundDeleteTests.GeneralPredicateMatchesPairs` | `SqlDeleteUsingTests.ForeignKeyFailureIsAtomic` | None |
| DML-07 | `SqlMutationCriteriaTests.ConflictUpdateHonorsPredicate` | `SqlMutationCriteriaTests.ConflictUpdateHonorsPredicate`, `SqlConflictTests.InvalidConflict` | None |
| DML-08 | `SqlMutationCriteriaTests.StoresExpectedRows` | `SqlMutationCriteriaTests.FailedStatementKeepsSnapshot` | None |
| DML-09 | `SqlMergeActionTests.ConditionalActionsReturnAffectedRows` | `SqlMergeBindingTests.InvalidMerge`, `SqlMergeDurableTests.UniqueConflictRollsBackMerge` | None |
| DML-10 | `SqlMergeActionTests.ConditionalActionsReturnAffectedRows` | `SqlMutationCriteriaTests.FailedStatementKeepsSnapshot`, `SqlCompoundMergeTests.DuplicateMatchesRollBack` | None |
| DML-11 | `SqlMutationCriteriaTests.StoresExpectedRows`, `SqlCheckTests.ConstraintsAndNulls` | `SqlCheckTests.FailedBatchAndUpdateRollBack` | None |
| DML-12 | `SqlMutationCriteriaTests.RelatedDeletesFollowTransaction` | `SqlMutationCriteriaTests.RelatedDeletesFollowTransaction`, `SqlForeignKeyTests.ParentMutationsRespectReferences` | None |
| DML-13 | `SqlMutationCriteriaTests.UnchangedUpdateReturnsRow`, `SqlMutationCriteriaTests.StoresExpectedRows` | `SqlWriteBindingTests.RejectsMalformedCommands` | None |
| DML-14 | `SqlMergeDurableTests.MergeReturningSurvivesReopen` | `SqlMergeFailureTests.ThirdActionFailureRestoresTableAndIndex` | None |
| DML-15 | `SqlMutationCriteriaTests.OverlappingUniqueKeysConflict`, `WriteRetryConcurrencyTests.ConflictingWritersRetryAndCommit` | `SqlMutationCriteriaTests.OverlappingUniqueKeysConflict`, `BoundedDeliveryTests.OverlappingCommands` | None |
| DML-16 | `SqlMutationCriteriaTests.ColdSignalsMatchDirectExecution` | `SqlMutationCriteriaTests.ColdSignalsReportSameErrors` | None |
| SELECT-01 | `SqlSourceFormTests.SourceFormsProduceRows`, `SqlSourceFormTests.EmptySourceFreeSchema` | `QuerySourceTests.InvalidConversionsPropagate` | None |
| SELECT-02 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlQueryCriteriaTests.ReturnsExpectedNames`, `SqlQueryCriteriaTests.EmptyResultsKeepNames`, `SelectAliasTests.MatchesExplicitAlias`, `SelectAliasTests.EveryEntryPointAcceptsAlias` | `ColumnSelectionTests.MissingOrAmbiguous`, `SelectAliasTests.InvalidAliasesFail` | None |
| SELECT-03 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlQueryCriteriaTests.ReturnsExpectedNames` | `ColumnSelectionTests.Invalid` | None |
| SELECT-04 | `QueryDuplicatesTests.OrderedRepresentativeAndCompleteRow` | `DistinctOnTests.InvalidList` | None |
| SELECT-05 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.NegativeLimitFailsBeforeEnumeration`, `QuerySliceTests.InvalidCounts` | None |
| SELECT-06 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlQueryCriteriaTests.EmptyResultsKeepNames` | `SamplingTests.Invalid` | None |
| SELECT-07 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `QuantifierTruthTableTests.ExhaustiveTruthTable` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `ScalarSubqueryTests.MultipleRowsThrowInvalidOperationException` | None |
| SELECT-08 | `GroupedCorrelationTests.RandomizedReference`, `GroupedCorrelationTests.CorrelatedDefinitions`, `WindowClauseExpressionsTests.RandomizedReference`, `SqlQueryCriteriaTests.ReturnsExpectedRows`, `NestedCorrelationTests.RepeatedOuterKey` | `CorrelatedScalarTests.MultipleMatchingRowsThrow` | None |
| SELECT-09 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlMaterializationTests.SharedWithinEnumeration` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlVolatileCteTests.AliasArity` | None |
| SELECT-10 | `SqlRecursionCriteriaTests.ReturnsExpectedRows`, `VolatileRecursionTests.PrefixResumesOnce`, `VolatileRecursionTests.LimitStopsCycle`, `VolatileRecursionTests.SharedCycle`, `SqlRecursionSpillTests.OrdinaryRecursionMatchesRowsAndActuallySpills`, `SqlRecursionSpillTests.EarlyLimitPreservesMaterializationDemand` | `SqlRecursionCriteriaTests.EndlessRecursionStopsOnCancellation`, `RecursiveUnionTests.InvalidShape` | None |
| SELECT-11 | `SqlRecursionCriteriaTests.ReturnsExpectedRows`, `SqlKeyedRecursionTests.LastValueWins` | `SqlKeyedBindingTests.RejectsInvalidShape` | None |
| SELECT-12 | `SqlRecursionCriteriaTests.ReturnsExpectedRows`, `SqlKeyedRecursionTests.UnionConvergesOnUnchangedPayload`, `QueryKeyTests.CompositeNullKeys_ReplaceMatchingRows` | `SqlRecursionCriteriaTests.RecursivePayloadConversionFails`, `SqlRecursionCriteriaTests.EndlessRecursionStopsOnCancellation`, `MutualTypeTests.KeyedAnchorConversionChecksOverflow`, `MutualTypeTests.StepConversionChecksOverflow` | None |
| SELECT-13 | `SqlRecursionCriteriaTests.ReturnsExpectedRows`, `RecursivePolicyMutualTests.ThreeMembersInheritStepAndOuterPolicy`, `MutualTypeTests.ThreeMembersPropagateWidening`, `MutualTypeTests.KeyedMembersPropagateWidening`, `SqlRecursionSpillTests.MutualMembersShareGenerationAndRowLimit` | `SqlRecursionCriteriaTests.ConflictingPoliciesFailBeforeEnumeration`, `RecursivePolicyBranchTests.EmptyMutualConflict` | None |
| SELECT-14 | `SqlRecursionCriteriaTests.ReturnsExpectedRows`, `RecursivePolicyPayloadTests.EquivalentPayloadRetainsFirstRow` | `SqlRecursionCriteriaTests.EndlessRecursionStopsOnCancellation`, `RecursivePolicyConflictTests.ConflictingAnchorAndStepPolicies` | None |
| SELECT-15 | `SqlRecursionCriteriaTests.RowLimitCountsCandidatesBeforeFolding`, `RecursiveLimitCaptureTests.QueryRetainsBoundLimitAfterReset`, `RecursiveLimitOrdinaryTests.Iterations_ExactLimit_AllowsEmptyFinalRound` | `SqlRecursionCriteriaTests.RowLimitCountsCandidatesBeforeFolding`, `RecursiveLimitMutualTests.RowLimitIsSharedAcrossMembers`, `RecursiveLimitRollbackTests.RowLimitFailureRollsBackOnlyStatement`, `SqlRecursionSpillTests.LogicalLimitsStillFailAndReleaseRuns`, `SqlRecursionSpillTests.ResourceFailuresReleaseOwnedRuns` | None |
| AGGREGATE-01 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.RejectsInvalidQuery` | None |
| AGGREGATE-02 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlGroupedFilterTests.FilteredCountsAndSumsPerGroup` | `SqlOrderClauseTests.InvalidClause` | None |
| AGGREGATE-03 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `GroupingSetTests.RepeatedSets` | `GroupingFunctionTests.InvalidClause` | None |
| AGGREGATE-04 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `QuantileTests.FractionLists` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `QuantileTests.Invalid` | None |
| AGGREGATE-05 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlWindowBoundsTests.InvalidBoundariesThrow` | None |
| AGGREGATE-06 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlWindowExclusionTests.InvalidExclusionThrows` | None |
| AGGREGATE-07 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlWindowNullTests.InvalidModifierThrows` | None |
| AGGREGATE-08 | `SqlGroupedWindowTests.WindowsUseCompletedGroups`, `SqlGroupedWindowTests.GroupKeysResolveBeforePrivateOperands`, `SqlSessionCriteriaTests.ObservedLeadersMatchBatch` | `SqlGroupedWindowTests.RejectsInvalidGroupedWindow` | None |
| AGGREGATE-09 | `SqlQueryCriteriaTests.ReturnsExpectedRows` | `SqlQueryCriteriaTests.RejectsInvalidQuery`, `SqlWindowSlidingTests.InvalidFunctionThrows` | None |
| AGGREGATE-10 | `SqlSessionCriteriaTests.ObservedLeadersMatchBatch`, `SqlSessionCriteriaTests.ObservedLeadersAfterSpilledInput`, `ApproximateAggregateMergeTests.SeededDistinctMergeOrders`, `ApproximateAggregateMergeTests.SeededQuantileMergeOrders`, `ApproximateAggregateMergeTests.SeededHeavyHitters`, `SqlWindowSpillTests.FixedRowsUseIntegerBatchUnderForcedSpill`, `SqlWindowSpillTests.PeerFramesAndQualifyMatchRowEngineUnderForcedSpill` | `SqlSessionCriteriaTests.WindowOrderingObservesCancellation`, `SqlWindowSpillTests.UnsupportedOrOversizedWindowReportsMemoryLimit` | None |
| OPS-01 | `SqlViewJoinDeclarationTests.EmptyJoin`, `SqlViewJoinDeclarationTests.RecoveredJoin`, `SqlOperationCriteriaTests.DescribeDoesNotScan` | `SqlOperationCriteriaTests.DescribeDoesNotScan`, `SqlDescribeTests.ProjectionDescription` | None |
| OPS-02 | `SqlOperationCriteriaTests.ShowTablesUsesSnapshot`, `SqlDescribeTests.ShowCatalog` | `SqlDescribeTests.ShowCatalog` | None |
| OPS-03 | `SqlQueryCriteriaTests.ReturnsExpectedRows`, `SqlSummarizeTests.EmptyAndNullSummary` | `SqlSummarizeTests.MalformedSummary` | None |
| OPS-04 | `SqlOperationCriteriaTests.ColumnDefaultsMatchDescribe`, `SqlInformationTests.ColumnsReflectDeclarations`, `SqlTableIdentityTests.RecreatedTableChangesIdentity`, `SqlTableIdentityTests.IdentitySurvivesRecovery` | `SqlTableIdentityTests.StoredIdentityValidation`, `SqlOperationCriteriaTests.ColumnDefaultsMatchDescribe` checks an absent table | None |
| OPS-05 | `SqlSessionSettingTests.MemoryLimit`, `SqlSessionSettingTests.MemoryLimitTakesEffect`, `SqlArithmeticSettingTests.AssignmentAndReset`, `SqlArithmeticSettingTests.SettingsAreIndependent` | `SqlSessionSettingTests.MemoryLimit`, `SqlSessionSettingTests.InvalidKeepsOldValue`, `SqlArithmeticSettingTests.InvalidValueIsAtomic`, `SqlNativeSettingsTests.RejectsNearMatches` | None |
| OPS-06 | `SqlOperationCriteriaTests.TableInfoFormsMatch`, `SqlTableInfoTests.Metadata` | `SqlOperationCriteriaTests.TableInfoFormsMatch`, `SqlTableInfoTests.Relations` | None |
| OPS-07 | `SqlOperationCriteriaTests.CheckpointStorageIsInspectable`, `SqlStorageFormatTests.CheckpointDiagnosticsMatchPhysicalFile` | `SqlOperationCriteriaTests.CheckpointStorageIsInspectable`, `SqlStorageLogicalTests.StorageInfoRejectsView` | None |
| OPS-08 | `ShellApplicationTests.CsvInvocation` | `ShellApplicationTests.InvalidInvocation`, `ShellApplicationTests.CsvInvocation` checks syntax errors | None |
| OPS-09 | `SqlOperationCriteriaTests.ImportPreservesQuotedFields`, `ShellImportTests.PreservesQuotedRecords` | `ShellImportTests.RollsBackDefaultImport`, `ShellImportTests.RejectLimitRollsBackCreation`, `SqlCopyTests.FailedLoadsAreAtomic` | None |
| OPS-10 | `ShellApplicationTests.OnceOutput`, `ShellCommandTests.OutputDestinations` | `ShellCommandTests.OutputFailureRecovery` | None |
| OPS-11 | `SqlOperationCriteriaTests.RestoreUsesCapturedRows`, `SnapshotBackupTests.RecoversCapturedCommit` | `SqlOperationCriteriaTests.RestoreUsesCapturedRows`, `MalformedInputRegressionTests.RetainedCheckpointsAreInvalidData` | None |
| OPS-12 | `SqlDiagnosticLogTests.BoundedAndCancellable`, `SqlDiagnosticLogTests.ReopenAsync`, `SqlDiagnosticEventTests.Correlates`, `SqlDiagnosticEventTests.ShutdownOnce`, `ShellDiagnosticsTests.CommandWritesPrivateBundle`, [`OperationalDrills.cs`](../scripts/OperationalDrills.cs) | `SqlDiagnosticEventTests.ClassifiesFailures`, `SqlDiagnosticEventTests.RetryDeadline`, `ShellDiagnosticsTests.OptionKeepsExistingFile` | Open Linux full-volume drill and combined Linux and macOS runs |

## Session and projection coverage

- `SqlPreparedCteTests` and `SqlPreparedCteValidationTests` cover parameters in common table expressions and the outer query, snapshot binding and rejection of mutations inside read templates.
- `SqlPreparedDecimalParameterTests` and `SqlPreparedCompositeTests` exercise declared decimal, list and struct conversions, including null and invalid values.
- `SqlVariableSubqueryTests` checks one-column scalar assignments against snapshots, staged changes and file-backed handles.
- `SqlQuotedProjectionAliasTests` checks quoted result names, escaped quotes and malformed aliases. This coverage applies to projection labels. `SqlQuotedIdentifierTests.Queries`, `Changes` and `Rejections` cover general quoted DDL and DML names; `SqlQuotedStorageTests.Reopens`, `Copies` and `Exports` cover recovery and transfer.
- `SelectAliasTests` and `SelectAliasSyntaxTests` check select-list aliases without `AS`, including quoted names, stored definitions after reopen, and original error offsets. Reserved words still end the expression and need `AS` to be used as an alias.

## Qualification and approved limits

The S1–S13 SQL implementation work is present in PR #809. Engine-wide test totals and platform qualification are pending final run evidence; see [engine qualification](readiness-audit/EngineQualification.md). See [chapter 23](TypeFunctionConformanceInventory.md#additional-contracts-in-chapter-23) for EXTRA-01 through EXTRA-06.

- SQLFRONT-05, 10, 15 and 16 have separator, ambiguity, original-source span and parser-budget evidence. `SqlConnectionScriptTests`, `SqlConnectionTransactionTests` and `SqlConnectionCancellationTests` cover full-script preflight, state across calls, rollback, cancellation, disposal and recovery.
- DDL-08, 10, 12a, 12b and 13 have generated-column, dependency, macro-scope and named-type evidence, including rejection and recovery. `SqlViewJoinDeclarationTests.EmptyJoin`, `RecoveredJoin` and `IncompatibleSharedKeys` cover metadata-only join declarations and invalid shared keys.
- `SqlQuotedIdentifierTests.Queries`, `Changes` and `Rejections` and `SqlQuotedStorageTests.Reopens`, `Copies` and `Exports` cover quoted names, aliases, group ordering, errors and transfer. Computed expressions without a static declaration can still report an unknown type; see `SqlViewExpressionMetadataTests.UnknownExpressions`.
- D4 is the approved limit of one writable database per transaction. `SqlDefinitionCriteriaTests.ReadOnlyAttachmentKeepsState`, `SqlAttachmentFileTests.WritableSqlAttachmentPersistsAfterDetach` and `SqlConnectionTransactionTests.CatalogGuard` cover attachment effects and rejected access. Explicit connection transactions currently use the primary catalog.
- OPS-12 has bounded-log, cancellation, private-bundle and portable drill evidence on Windows. Linux full-volume and combined Linux/macOS operational qualification remain for F1. See [engine qualification](readiness-audit/EngineQualification.md). R18 performance and platform release gates remain separate from SQL semantic evidence.
