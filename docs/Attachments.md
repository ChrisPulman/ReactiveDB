# Attached databases

A `DatabaseConnection` combines a primary database with additional databases under connection-local aliases. Use it to query tables across databases and select the active catalog and schema for unqualified names. Attachments are not persisted as part of the primary database and must be attached again on a new connection.

## Attach and detach

Run attachment statements through the connection's SQL command API:

```sql
ATTACH ':memory:' AS scratch;
ATTACH 'warehouse.dbrx' AS warehouse (READ_ONLY);
ATTACH 'staging.dbrx' AS staging (READ_WRITE);
DETACH scratch;
```

`READ_WRITE` is the default when the option is omitted. A read-only attachment rejects mutations. `ATTACH` and `DETACH` return an affected-row count of zero. Alias names are case-insensitive, start with a letter or underscore, and otherwise contain only letters, digits and underscores. `main`, `temp`, `reactivedb`, `information_schema` and `pg_catalog` are reserved. A duplicate alias fails, as does detaching an alias that is not attached.

File attachments require a trusted directory configured through the connection’s `attachmentRoot` argument. The checkpoint, lock file and journal must stay within this directory. Keep it under the host’s control because path checks cannot prevent another process from swapping a link after validation. Opening a missing database read-only fails. A database with committed journal segments can reopen before its first checkpoint. SQL read-only mode still takes the exclusive file lease and requires write access to the lock sidecar.

## Query and change attached tables

Qualify an attached table with its alias, or with its alias and schema. Use explicit row aliases for joins across databases:

```sql
SELECT p.id, w.quantity
FROM products p
JOIN warehouse.inventory w ON p.id = w.id;

SELECT id FROM warehouse.reporting.inventory;
INSERT INTO staging.inventory VALUES (1, 10);
UPDATE staging.inventory SET quantity = 20 WHERE id = 1;
DELETE FROM staging.inventory WHERE id = 1;
CREATE TABLE scratch.items (id INTEGER);
DROP TABLE scratch.items;
CREATE SCHEMA staging.reporting;
DROP SCHEMA staging.reporting;
```

Initially unqualified names resolve within the primary database. They use the selected catalog and schema after `USE`; attachments are not searched in order. A command can have one write target and cross-catalog write dependencies are not supported. Attachment routing covers the table and schema operations shown above, rather than every SQL statement or catalog object.

## Select the active catalog and schema

Run `USE` through the connection. `USE warehouse` selects the attachment and its `main` schema. `USE warehouse.reporting` selects that schema in the attachment. A schema name alone, such as `USE reporting`, selects a schema within the active catalog, unless the name is an attachment alias. `USE reactivedb` selects the primary catalog and its `main` schema. The schema must exist.

```sql
USE warehouse;
SELECT id FROM inventory;
USE reporting;
SELECT id FROM inventory;
USE reactivedb;
SELECT id FROM products;
```

The selection belongs to this connection and does not change other connections or the underlying database handle's selection. It lasts until changed or the connection closes. An active attachment cannot be detached. Select another catalog first, then detach it. An explicitly qualified reference can still target another catalog, including `reactivedb.main.products` for the primary database.

Selecting a read-only attachment does not grant write access. Unqualified mutations targeting it are rejected, as are explicitly targeted writes to it. A mutation cannot write across catalogs or depend on relations in another catalog. **Transaction limit.** A transaction can write to only one database. Explicit `BEGIN` requires the connection's default catalog. A selected schema of that database stays selected in the transaction. To run an explicit transaction against another writable database, open a connection with that database as its primary. If a later transaction fails, earlier commits remain in effect.

Host-registered live attachments are read-only. See [SQL integration](SqlIntegration.md#live-database-attachments) for registration, query routing and predicate pushdown.

## Discover attached catalogs

Use a connection query to inspect the primary and attached catalogs. `SHOW DATABASES` lists `reactivedb` first, followed by attached aliases in ordinal order. `SHOW ALL TABLES` includes tables and views from the primary catalog followed by each attached catalog in that alias order. Its `database` column identifies the owning catalog. Relations within each catalog follow stored catalog-key order. `PRAGMA show_tables_expanded` provides the same expanded listing.

```sql
SHOW DATABASES;
SHOW ALL TABLES;
SHOW SCHEMAS FROM warehouse;
SHOW TABLES FROM warehouse;
SHOW TABLES FROM warehouse.reporting;
SHOW warehouse.reporting.inventory;
DESC warehouse.reporting.inventory;
DESCRIBE warehouse.reporting.inventory;
```

`SHOW TABLES FROM warehouse` lists the attachment's `main` schema. Add a schema to list that schema instead. `SHOW`, `DESC` and `DESCRIBE` can describe a qualified attached table or view. A view's projected metadata is resolved in its owning database, including its underlying views and tables.

Unqualified `SHOW TABLES` includes the active schema and its catalog's temporary relations. Use `SHOW TABLES FROM temp` for only temporary relations. `SHOW ALL TABLES` identifies these relations in its `temporary` column.

When an attachment alias matches a primary schema name, the alias wins in a scoped reference such as `SHOW TABLES FROM warehouse` or `warehouse.inventory`. Use `reactivedb.warehouse.inventory` for the primary schema's relation, or `SHOW TABLES FROM reactivedb.warehouse` for its listing. Unqualified relations resolve in the active catalog and schema.

## Primary-key lookups

A query such as `SELECT reading FROM archive.main.readings WHERE id = 42` can use the same integral primary-key lookup as an unqualified query after `USE archive`. The shortcut accepts a direct list of unquoted columns and a single integral key equality. Other shapes use normal query planning.

ReactiveDB can reuse parsed SQL while the caller retains the query string. It resolves the catalog alias on every execution and binds against the captured table layout. Reattaching another database under the same name therefore changes future reads without changing previously captured results.

## Lifetime and ownership

`AttachAsync` can borrow an existing `Database` or `DatabaseFile`. The caller keeps ownership of these handles and the primary database. The connection closes files it opens by path on detach or disposal. `AttachedDatabases` lists the attached aliases, excluding the primary database.

`QuerySql` captures a committed snapshot of each referenced database during binding. Independent databases can commit between captures. An existing query can finish after detachment, while later queries use the new set of aliases. See [SQL conformance](SqlConformance.md) for the scope of the executable inventory.
