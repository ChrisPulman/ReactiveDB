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
SELECT * FROM reactivedb_databases();
SELECT * FROM reactivedb_settings();
SELECT * FROM reactivedb_version();
SELECT * FROM reactivedb_prepared_statements();
SELECT * FROM reactivedb_variables();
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

The function catalog lists captured scalar and table macros, plus selected built-in scalar, aggregate and table signatures. It is incomplete. The dependency catalog resolves stored view sources and foreign keys. Generated definitions and unavailable descriptive fields can be null.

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

`current_setting` accepts the setting names `schema` and `search_path` to inspect the current handle.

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
