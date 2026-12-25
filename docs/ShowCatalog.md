# Catalog discovery

Use `SHOW DATABASES` to list the primary database, `reactivedb`, and the connection's attached database aliases. The result has one column, `database_name`. The primary name appears first, followed by attached aliases in ordinal name order.

Use `SHOW SCHEMAS` to list schemas in the active database. `SHOW SCHEMAS FROM database` lists schemas in a named primary or attached database. The result has one `schema_name` column, ordered by name; it includes `main`, `information_schema` and user schemas. Unknown database names raise an error.

Use bare `SHOW` or `SHOW TABLES` for the names of tables and views in the selected schema. Connections start in `reactivedb.main`. Use [queryable PRAGMA listings](pragma-table-discovery.md) to filter or join these results. `SHOW TABLES FROM scope` selects a database's `main` schema or a schema in the active database. `SHOW TABLES FROM database.schema` selects a schema in the named database. The result has one `name` column, ordered by the stored names using ordinal comparison. `information_schema` contains no user tables for this listing; an unknown catalog or schema raises an error.

```sql
CREATE TABLE stock (id INTEGER PRIMARY KEY, sku TEXT);
CREATE VIEW codes (product) AS SELECT sku FROM stock;

ATTACH ':memory:' AS scratch;
CREATE SCHEMA scratch.reporting;
CREATE TABLE scratch.reporting.orders (id INTEGER, item TEXT);

SHOW DATABASES;
SHOW SCHEMAS FROM scratch;
SHOW TABLES FROM reactivedb.main;
SHOW TABLES FROM scratch;            -- scratch.main
SHOW TABLES FROM scratch.reporting;
SHOW ALL TABLES;
```

Identifiers in listing scopes can be quoted, for example `SHOW TABLES FROM "scratch"."reporting"`. Attachment aliases are resolved without regard to case. If a single-part scope matches both an attachment alias and a primary schema, it selects the attachment; use `reactivedb.schema` to select the primary schema. Attachments belong to the connection and appear in discovery while attached.

`SHOW ALL TABLES` returns one row per user table or view across the primary and attached catalogs. `PRAGMA show_tables_expanded` returns the same expanded listing.

| Column | Meaning |
| --- | --- |
| `database` | `reactivedb` or the attached database alias. |
| `schema` | `main`, a user schema or `temp`. |
| `name` | Table or view name. |
| `column_names` | Column names in declaration or projection order. |
| `column_types` | Corresponding declared type names, using the same metadata as `information_schema.columns`. |
| `temporary` | Whether the object is temporary in its catalog. |

The expanded listing places the primary catalog first and attached catalogs afterward in ordinal alias order. Within each catalog, entries use ordinal order of their stored catalog keys. This gives a stable order for an unchanged catalog; it is not a global sort by the displayed schema and relation names.

For the example, the expanded listing includes the `codes` view and `stock` table in `reactivedb.main`, and `orders` in `scratch.reporting`. The view has one column named `product`, while `stock` has `id` and `sku`. Direct columns, literals and explicit casts can retain their types through aliases and view chains. For example, the following description reports an INTEGER and a BIGINT without attempting the invalid conversion.

```sql
CREATE VIEW constants AS SELECT 1 AS id, CAST('bad' AS BIGINT) AS hazard;
CREATE VIEW renamed AS SELECT hazard AS reading, id FROM constants;
DESCRIBE constants;
SHOW renamed;
```

The second view reports BIGINT followed by INTEGER. Describing a view never reads its rows. Selecting the invalid cast still fails at execution. Expressions with no static declaration, and views over unsupported source shapes such as joins, can report a null type.

Use `SHOW`, `DESC` or `DESCRIBE` with a relation name to inspect its columns. Names may be schema-qualified or catalog-and-schema-qualified, and quoted identifiers preserve their boundaries. A query can also be described without reading its rows:

```sql
SHOW stock;
DESC reactivedb.main.stock;
DESCRIBE scratch.reporting.orders;
DESCRIBE SELECT sku AS product FROM stock;
```

Descriptions return `column_name`, `column_type`, `null`, `key`, `default` and `extra` in column order. Table descriptions identify primary keys and single-column unique keys; query descriptions report projection metadata without copying source constraints. `PRAGMA table_info` is another way to inspect individual columns and constraints.

Discovery reads the catalog snapshots captured for the statement, including attached catalogs. A later catalog change is visible to a later statement; it does not alter a listing already captured by an earlier statement.
