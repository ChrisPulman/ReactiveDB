# PRAGMA catalog discovery

`PRAGMA show_tables` lists table and view names in the connection's active schema. `PRAGMA show_tables_expanded` returns the expanded listing across the primary and attached catalogs, with database, schema, relation, column and temporary metadata. Both accept optional empty parentheses. Their zero-argument table functions return the same respective results and can be projected and filtered in SQL.

```sql
PRAGMA show_tables;
PRAGMA show_tables_expanded();
SELECT * FROM pragma_show_tables();
SELECT database, schema, name FROM pragma_show_tables_expanded();
```

Discovery reads the catalog snapshots captured for the statement, including staged transaction changes. Expanded discovery captures the primary and attached catalogs. Later changes appear in later statements and do not alter an already captured listing. See [Catalog discovery](ShowCatalog.md) for the expanded columns and ordering.

`PRAGMA database_list`, `PRAGMA version` and `PRAGMA platform` also accept optional empty parentheses. Their table-function forms can be used in queries.

```sql
PRAGMA database_list;
PRAGMA version();
PRAGMA platform;
SELECT seq, name, file FROM pragma_database_list();
SELECT * FROM pragma_version();
SELECT * FROM pragma_platform();
```

The database list has `seq`, `name` and `file` columns. `seq` is an integer. The primary `reactivedb` has sequence 0, followed by attached aliases in ordinal name order. `file` is always `NULL` to protect path privacy. Sequence values describe the current snapshot and can change as attachments change. `reactivedb_databases()` provides the same database identities and read-only flags. Its `database_oid` matches `seq`.

The version result matches `reactivedb_version()`. `PRAGMA platform` returns a single `platform` column containing the .NET runtime identifier. PRAGMA arguments, assignment forms and trailing statements are rejected.
