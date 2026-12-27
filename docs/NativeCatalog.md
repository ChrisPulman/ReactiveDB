# Native SQL catalog

ReactiveDB exposes catalog metadata as zero-argument table functions. Query them through SQL to inspect the objects visible to the database handle.

```sql
SELECT * FROM reactivedb_tables();
SELECT * FROM reactivedb_columns();
SELECT * FROM reactivedb_schemas();
SELECT * FROM reactivedb_views();
SELECT * FROM reactivedb_sequences();
SELECT * FROM reactivedb_constraints();
SELECT * FROM reactivedb_dependencies();
SELECT * FROM reactivedb_functions();
SELECT * FROM reactivedb_types();
SELECT * FROM reactivedb_keywords();
SELECT * FROM reactivedb_indexes();
SELECT * FROM reactivedb_index_methods();
SELECT * FROM reactivedb_databases();
SELECT * FROM reactivedb_settings();
SELECT * FROM reactivedb_version();
SELECT * FROM reactivedb_prepared_statements();
SELECT * FROM reactivedb_variables();
SELECT * FROM reactivedb_rejects();
SELECT * FROM reactivedb_reject_scans();
```

Each function takes no arguments. Use a SQL projection and filter to select the metadata you need. An empty result means the captured catalog has no applicable entries.

`reactivedb_tables()` reports relation names, schema and database names, snapshot identifiers, available row and column counts, flags and definition text. `reactivedb_columns()` reports column names and indexes, declared types, nullability and available default and numeric metadata. The following queries inspect a schema and list a table’s columns in declaration order.

```sql
SELECT schema_name, table_name, column_count
FROM reactivedb_tables()
WHERE schema_name = 'main';

SELECT table_name, column_name, data_type, is_nullable
FROM reactivedb_columns()
WHERE table_name = 'orders'
ORDER BY column_index;
```

Use `reactivedb_variables()` to list user-defined session variables with their values and inferred types. Prepared statements expose their SQL and declared parameter types. Both are scoped to the querying handle. Treat the results as potentially sensitive.

Use `reactivedb_rejects()` and `reactivedb_reject_scans()` to list the CSV records that file queries of this handle skipped with `store_rejects=true`. `RESET REJECTS` clears both tables. [Reject tables](SqlFileQueries.md#reject-tables) describes the columns and limits.

The function catalog lists captured scalar and table macros, plus selected [built-in scalar, aggregate and table signatures](FunctionDiscovery.md). It is incomplete. The dependency catalog resolves stored view sources and foreign keys. Generated definitions and unavailable descriptive fields can be null.

For macros, `reactivedb_functions()` reports the owning schema in `schema_name`
and the unqualified name in `function_name`. Definitions with the same name in
different schemas remain separate, as do overloads. Temporary macros report the
`temp` schema and have `temporary = true`. Dropping a schema with `CASCADE`
removes its macro entries from subsequent catalog snapshots.

```sql
SELECT schema_name, function_name, temporary
FROM reactivedb_functions()
WHERE function_name = 'calculate';
```

## Current schema and search path

`current_setting` accepts the setting names `schema` and `search_path` to inspect the current handle. [Session settings](SessionSettings.md) describes the other names, scope and reset.

```sql
SELECT current_setting('schema') AS active_schema;
SELECT current_setting('search_path') AS search_path;

CREATE SCHEMA IF NOT EXISTS reporting;
SET search_path = 'reporting, main';
SELECT current_setting('schema'), current_setting('search_path');
RESET search_path;
```

See [Catalog functions](CatalogFunctions.md) and [Schemas](Schemas.md) for related current-schema functions and search-path behavior.

## Snapshot identifiers and limits

Use object identifiers to join metadata within one captured snapshot. Retain database, schema and object names for later queries because ordinal identifiers can change when objects are created or dropped. Column indexes start at zero. The standard `information_schema.columns.ordinal_position` starts at one.

The catalog describes the embedded database. The reported counts and SQL text are useful for exploration. Use a database backup to preserve a complete schema and its data.

## Database and PRAGMA discovery

`reactivedb_databases()` includes the primary database and the connection's attached aliases, together with their read-only flags. Its `database_oid` corresponds to `seq` in `pragma_database_list()`: `reactivedb` is 0, followed by aliases in ordinal name order. These identifiers describe a snapshot and can change after attachments change. The `file` column of `pragma_database_list()` is always `NULL` to protect path privacy.

```sql
SELECT * FROM reactivedb_databases();
SELECT seq, name, file FROM pragma_database_list();
SELECT * FROM pragma_version();
SELECT * FROM pragma_platform();
SELECT * FROM pragma_show_tables();
SELECT * FROM pragma_show_tables_expanded();
```

`pragma_version()` returns the same metadata as `reactivedb_version()`, while `pragma_platform()` returns only platform information. `pragma_show_tables()` lists relations in the connection's active schema; `pragma_show_tables_expanded()` captures relations across the primary and attached catalog snapshots. Their PRAGMA statement forms and snapshot behavior are described in [PRAGMA catalog discovery](pragma-table-discovery.md).
