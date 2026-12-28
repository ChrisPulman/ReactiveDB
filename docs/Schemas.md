# Schemas, search path, temporary objects and macros

The primary catalog is `reactivedb`. A `DatabaseConnection` can also bind [attached databases](Attachments.md) by alias. Tables and views live in `main` unless they are created in a user schema or as temporary objects.

```sql
CREATE SCHEMA IF NOT EXISTS reporting;
CREATE TABLE reporting.totals (id INTEGER PRIMARY KEY, amount DOUBLE);
SELECT amount FROM reactivedb.reporting.totals;
DROP SCHEMA reporting CASCADE;
```

## Schemas

`CREATE SCHEMA [IF NOT EXISTS] name` and `DROP SCHEMA [IF EXISTS] name [CASCADE | RESTRICT]` accept an optional `reactivedb.` prefix. Names compare without regard to case. `main`, `temp`, `information_schema` and `pg_catalog` are built in and cannot be created or dropped. `DROP SCHEMA` fails for a nonempty schema unless `CASCADE` is given. `CASCADE` drops the schema's tables and views and their constraints, but fails if a table in another schema still references one of them.

Qualified names (`schema.name` or `reactivedb.schema.name`) work in `CREATE`, `DROP`, `ALTER`, `INSERT`, `UPDATE`, `DELETE`, `TRUNCATE`, `MERGE`, `DESCRIBE`, `FROM`, `JOIN`, `REFERENCES` and `CREATE INDEX ... ON`. `ALTER TABLE s.t RENAME TO u` keeps the table in `s`; `RENAME TO other.u` moves it. An unknown schema raises `KeyNotFoundException`. `information_schema.schemata`, `information_schema.tables`, `information_schema.columns`, `information_schema.views`, `reactivedb_tables()`, `reactivedb_columns()`, `SHOW SCHEMAS` and `SHOW TABLES FROM schema` report the owning schema.

Sequences and indexes are database-wide. [Scalar and table macros](SqlMacroArguments.md#schemas-and-search-path) follow the schema search path. A qualified macro call selects its named schema even when a temporary macro shadows the same name.

## Search path

`USE schema`, `USE reactivedb[.schema]`, `SET schema = name`, `SET search_path = 'a, b'` (or `TO`) and `RESET search_path` change the search path of one `Database` or `DatabaseFile` handle. The default path is `main`. An unqualified name resolves to a temporary object first, then to the first schema on the path that has it; a name found nowhere stays in `main`. Unqualified `CREATE TABLE` and `CREATE VIEW` use the first schema on the path. `reactivedb.name` means `main.name`, unless a schema has the name `reactivedb`. `current_schema` returns that schema.

The setting takes effect immediately, is not undone by `ROLLBACK`, does not publish a version and is not stored, so a reopened file starts at `main`. Every schema on the path must exist when it is set. If a schema on the path is dropped later, names in it no longer resolve, and an unqualified creation that would use it fails.

## Temporary tables and views

`CREATE TEMP TABLE`, `CREATE TEMPORARY TABLE`, `CREATE TEMP VIEW` and `CREATE TABLE temp.name` create objects in the `temp` schema. A temporary object hides a persistent object with the same unqualified name until it is dropped; `main.name` still reaches the persistent one. Temporary objects follow transactions and savepoints like other catalog changes, and belong to the connection that creates them. Closing the connection or returning a pooled lease discards them. They never enter a checkpoint or journal. A persistent view cannot read a temporary object, and `CREATE TEMP TABLE s.name` with a user schema is rejected. `information_schema.tables` reports them as `LOCAL TEMPORARY`.

Direct SQL on a `Database` or `DatabaseFile` uses that handle’s implicit session. Its `Current` snapshots and direct write transactions see that session’s temporary tables, views and macros. Each `DatabaseConnection` or `OpenSqlSession` starts with an empty temporary catalog. Connections can use the same temporary names independently. `SHOW TABLES`, `SHOW ALL TABLES` and `information_schema` expose only the caller’s temporary relations alongside visible persistent objects. Role restrictions still apply.

`ALTER TABLE t DROP COLUMN c` defaults to `RESTRICT`. If a view needs the column, the statement fails before changing the table or views. An explicit `CASCADE` removes affected views and their dependent views in the same transaction. Views that use only surviving columns remain available.

## Macros

```sql
CREATE MACRO twice(x) AS x + x;
CREATE MACRO rows_after(n) AS TABLE SELECT i FROM range(5) AS r(i) WHERE i > n;
SELECT twice(3), * FROM rows_after(2);
DROP MACRO twice;
```

`CREATE [OR REPLACE] MACRO name(params) AS expression` defines a scalar macro, and `... AS TABLE query` a table macro. `FUNCTION` is accepted in place of `MACRO`; `IF NOT EXISTS` keeps an existing definition. `DROP MACRO [TABLE] [IF EXISTS] name` removes either kind. A call is replaced by the parenthesized body, with each parameter replaced by its parenthesized argument. A table macro can only be called after `FROM` or `JOIN` and becomes a derived table named after the macro unless it has an alias. Views store the expanded text, so dropping a macro does not change them.

Macros support [default expressions, named arguments and disjoint overloads](SqlMacroArguments.md). A type after a parameter name inserts a checked SQL cast at each use. `TEMP` and `TEMPORARY` definitions shadow permanent macros for the lifetime of the database instance. `DROP TEMP MACRO` removes only a temporary definition. Signature checks run at creation and SQL expressions bind at invocation. Direct recursion in a body or default is rejected. Expansion allows 32 passes and up to 1,048,576 UTF-16 code units of substituted bodies in each pass. Parameters bind to unqualified references. Explicit `AS` aliases, function names, named argument labels and qualified column names remain intact. Qualify column references that share a name with a parameter.

## Storage

Schema-qualified objects are stored under the key `schema⁀name`, using U+2040 (CHARACTER TIE) as the separator. `main` objects keep their plain names. Schema names cannot contain U+2040. Schemas and macros are stored as reserved catalog entries whose key starts with U+0000: `["\u0000schema", name, name]` or `["\u0000macro", name, definition]` to add, and `[kind, name]` in a journal or checkpoint record to remove.

New payloads record the embedded time-zone release `2025b` immediately after their commit GUID fields. They use `ReactiveDB/Checkpoint4` and `ReactiveDB/WAL3` or a newer version that the catalog needs: Checkpoint5 and WAL4 for generated columns, Checkpoint6 and WAL5 for named types, Checkpoint7 and WAL6 for SQL tables with a durable identity, which every new SQL table has, Checkpoint8 and WAL7 for quoted names, Checkpoint9 and WAL8 for spatial, vector and collated indexes, and Checkpoint10 and WAL9 for roles. A file of another release opens, and [everything that depends on zone rules is rebuilt](ZoneMetadata.md#files-of-another-release). Supported older payloads remain readable without rewriting them. These payload tags do not change physical framing: legacy digest framing, `RDBPAGE1` and `RDBRX003` remain distinct existing container formats.

Reserved schema and macro entries are accepted in supported catalog-aware payloads (Checkpoint3 and WAL2 or newer). Dropping all persistent schemas or macros does not lower the writer version. Temporary objects and search_path remain unpersisted.

Released packages `0.0.1-alpha.1` to `0.0.1-alpha.3` accept only `ReactiveDB/1` and `ReactiveDB/Checkpoint2` checkpoints and `ReactiveDB/WAL1` segments. They check the tag before they read any entry of that payload, so they refuse a gated file instead of misreading it. They do not name the version: alpha.1 and alpha.2 report `Unsupported ReactiveDB checkpoint format.` or `Unexpected journal format, version or parent commit.`, and alpha.3 reports `Malformed recovery payload.`. Alpha.4 and alpha.5 also read Checkpoint3 and WAL2, and name the version of a newer payload that they refuse. `scripts/ReleasedStorageRollback.cs` checks this against each released package; see [legacy persistence fixtures](legacy-persistence-fixtures.md). A payload from a version newer than the current reader is refused with a message such as `Trying to read a ReactiveDB checkpoint with format version 11, but this version of ReactiveDB can only read checkpoint versions 1 to 10.`

Run `ATTACH` and `DETACH` through `DatabaseConnection`. An attached alias takes precedence over a same-named primary schema. Use `reactivedb.schema.table` for the primary schema in that case.
