# Catalog discovery

Use `SHOW DATABASES` to list the available database names. Its result has one column, `database_name`.

Use `SHOW SCHEMAS` to list the current database's schemas in name order. Its result has one `schema_name` column and includes `information_schema`, `main` and user schemas. An explicit database can be supplied as `SHOW SCHEMAS FROM reactivedb` or `SHOW SCHEMAS FROM "reactivedb"`. An unknown database raises an error.

Use `SHOW ALL TABLES` to inspect user tables and views in name order. Try it with a table and a view.

```sql
CREATE TABLE stock (id INTEGER PRIMARY KEY, sku TEXT);
CREATE VIEW codes (product) AS SELECT sku FROM stock;

SHOW DATABASES;
SHOW SCHEMAS;
SHOW ALL TABLES;
SHOW TABLES FROM reactivedb.main;
```

`SHOW ALL TABLES` returns one row per table or view.

| Column | Meaning |
| --- | --- |
| `database` | Database name (`reactivedb`). |
| `schema` | Schema name: `main`, a user schema or `temp`. |
| `name` | Table or view name. |
| `column_names` | Column names in declaration or projection order. |
| `column_types` | Corresponding type names, using the same metadata as `information_schema.columns`. |
| `temporary` | Whether the object is a temporary table or view of the current handle. |

For the example, the rows describe the `codes` view and the `stock` table. The view has one column named `product`, while `stock` has the columns `id` and `sku`. Computed fields and other projections without a known declared type can have a null type.

These commands read the catalog snapshot associated with the query. Use bare `SHOW` or `SHOW TABLES` when you only need names. You can scope `SHOW TABLES` with `FROM reactivedb`, `FROM main` or `FROM reactivedb.main`, which list `main`, or with a user schema name. The `information_schema` namespace contains no user tables. Unknown namespaces raise an error.

Use `DESCRIBE` and `PRAGMA table_info` for individual columns and constraints.
