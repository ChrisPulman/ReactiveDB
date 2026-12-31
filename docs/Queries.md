# ReactiveDB query guide

- Catalog and transaction queries resolve unquoted names from `FROM`. Use a source alias to qualify columns. Chain joins from left to right using a unique alias for each source. A stream's `QuerySql` overload uses the supplied stream and dictionary of column selectors.
- Query literal rows without creating a table. `SELECT 42 AS answer, 'it''s ready' AS message` returns a single row. `VALUES (1, 'a'), (2, NULL)` assigns names `col0` and `col1`. Rename them with `SELECT id, label FROM (VALUES (1, 'a'), (2, NULL)) AS items(id, label)`. Supported literals are signed integers, decimal fractions, strings, booleans and null. Each literal keeps its own CLR type.
- Generate signed 64-bit integers with `range(stop)`, `range(start, stop)` or `range(start, stop, step)`. The default start is zero and the default step is one. `range` excludes the stop value. `generate_series` includes it when reached. Both accept negative steps and reject zero. For example, `SELECT i FROM generate_series(5, 1, -2) AS t(i)` returns 5, 3 and 1.
- Global aggregates over an unfiltered integer series use the endpoints and step when the input is the series column or `COUNT(*)`. Arithmetic over completed reductions retains this optimization. Ordered `FIRST`, `LAST` and `ANY_VALUE` also use the bounds when the series column is the sole sort key. Computed arguments and order keys, `FILTER`, list, text and Boolean aggregates, grouping, `WHERE` and `HAVING` still require a scan. The count must fit in a signed 64-bit integer and sums must fit in a decimal.
- For a direct integer series scan, a standalone `WHERE i BETWEEN 10 AND 20` on the unqualified generated column with signed 64-bit integer literals filters up to 256 values at a time without boxing them. Bounds are inclusive, and matching values retain the series order, including for descending steps. This path checks cancellation between blocks and while emitting rows. Other predicates, including null bounds, still use the ordinary SQL evaluator.
- When such a filter feeds global aggregates that qualify for the endpoint shortcut above, the matching values form another progression, so the aggregates use its endpoints instead of scanning. For example, `SELECT COUNT(*), SUM(i) FROM range(9223372036854775807) t(i) WHERE i BETWEEN 1 AND 100` returns 100 and 5050 immediately. Grouping, `HAVING`, `FILTER` and computed arguments still scan the filtered values.

## Starting with FROM

You can start a query with the input relation. Omit `SELECT` to return every visible column. For a projection, put `SELECT` after the source and its joins, before `WHERE` or `GROUP BY`.

```sql
FROM range(4) t(n) WHERE n > 1 ORDER BY n
```

This returns 2 and 3. The next query adds one to each matching value and sorts the results in descending order, returning 4 and 3.

```sql
FROM range(4) t(n)
SELECT n + 1 AS value
WHERE n > 1
ORDER BY value DESC
```

The same syntax works with mapped asynchronous streams. In a compound query each operand can use its own clause order. The final `ORDER BY` applies to the combined result.

Use `ORDER BY name COLLATE NOCASE` to sort a text column case-insensitively. A projected expression such as `name COLLATE NOCASE AS key` carries its collation into `ORDER BY key`, `GROUP BY key`, and `SELECT DISTINCT`. Collation changes comparison, not the spelling of the returned text. `FETCH ... WITH TIES` uses the same collation as its sort key.

## Creating tables

Pass one statement at a time to `ExecuteSqlAsync` on a database, file or transaction. The following example creates a composite key, inserts a row with a default quantity, and copies a query into another table.

```sql
CREATE TABLE stock (
    warehouse INTEGER,
    product VARCHAR NOT NULL,
    quantity INTEGER DEFAULT 0 CHECK (quantity >= 0),
    cost DECIMAL(10,2),
    sku VARCHAR,
    UNIQUE (warehouse, sku),
    CHECK (cost >= 0),
    PRIMARY KEY (warehouse, product)
);
INSERT INTO stock (warehouse, product, cost) VALUES (1, 'Notebook', 2.50);
CREATE TABLE reorder AS SELECT warehouse, product FROM stock WHERE quantity = 0;
DROP TABLE IF EXISTS reorder;
```

- `CREATE TABLE` returns zero and fails if the name already exists. `CREATE TABLE IF NOT EXISTS` keeps an existing table. `CREATE OR REPLACE TABLE` builds the new table before replacing the old one. You can select from the original table while replacing it.
- Use simple names, or put a name that needs it in [double quotes](quoted-identifiers.md). Types include signed and unsigned integers, floating point, `DECIMAL`, `BOOLEAN`, `VARCHAR`, `DATE`, `TIME`, `TIMESTAMP`, [`INTERVAL`](Intervals.md) and `UUID`. The [conversion rules](#type-conversions) apply to incoming values. An invalid conversion aborts the statement.
- Use inline `PRIMARY KEY` for one column or a table-level key for multiple columns. Key columns cannot be null. Without a key, duplicate rows are independent. The private row identity is omitted from projections.
- Use `sku VARCHAR UNIQUE` for a globally unique SKU or `UNIQUE (warehouse, sku)` for one SKU per warehouse. Rows with a null in any component can repeat. An update can swap unique values between rows. Duplicate values in the final result reject the whole statement.
- A column or table `CHECK` rejects a row when its expression evaluates to false. A null result passes. Add `NOT NULL` when the value is required. Checks run on converted values including defaults.
- An omitted column uses its [declared default](#using-column-defaults). Explicit `NULL` remains null unless rejected by a constraint. `INSERT INTO table_name DEFAULT VALUES` inserts one row using all defaults.
- `CREATE TABLE ... AS` materializes a finite query and returns its row count. It copies values without copying constraints. Direct references to SQL table columns retain their declared types, including for empty selections. [Explicit casts](CastSchema.md) retain their target type, including decimal precision and scale, through direct aliases. [Aggregate and window declarations](ReductionSchemas.md) preserve known result types, including typed `LIST` and `ARRAY_AGG` element types. Expressions without a declaration infer scalar or list types from observed values. Empty or all-null expressions without a declared type use `INTEGER`. An observed empty list defaults to `INTEGER[]` if no element type can be inferred. Use `AS` to give computed expressions simple names.

SQL-created tables persist their declarations and values in `.dbrx` files. Pass an empty `DatabaseSchema` when all tables are SQL-created. For a mixed catalog, register the C# tables. The checkpoint includes each SQL declaration, and subsequent journal records store changed rows.

### Using column defaults

For a SQL-created table, use `DEFAULT` in a direct `VALUES` list or as the entire right side of an assignment. Each field uses the default of its target column, even when you change the column order. A column with no declared default receives null, subject to its constraints.

```sql
INSERT INTO stock (product, warehouse, quantity)
    VALUES ('Paper', 1, DEFAULT), ('Pencil', 1, 12)
    RETURNING product, quantity;
UPDATE stock SET quantity = DEFAULT WHERE product = 'Pencil' RETURNING quantity;
INSERT INTO stock (warehouse, product, quantity) VALUES (1, 'Paper', 3)
    ON CONFLICT (warehouse, product) DO UPDATE SET quantity = DEFAULT;
```

The first statement returns quantities 0 and 12. The update resets Pencil to 0. The conflict action resets Paper to 0. Use `ExecuteReturningAsync` for the first two statements and `ExecuteSqlAsync` for the last one.

Quoted `'DEFAULT'` is a string. Explicit `NULL` keeps its usual meaning. Standalone `VALUES` queries have no destination from which to obtain a default.

### Foreign keys

Create the referenced table first. Pass each statement separately to `ExecuteSqlAsync` or run them in order inside one `WriteAsync` transaction.

```sql
CREATE TABLE products (id INTEGER PRIMARY KEY, sku VARCHAR UNIQUE);
CREATE TABLE orders (id INTEGER PRIMARY KEY, product_id INTEGER NOT NULL REFERENCES products(id));
INSERT INTO products VALUES (1, 'NB');
INSERT INTO orders VALUES (10, 1);
```

Deleting product 1 now fails. Delete the order or move it to another existing product first. To remove the tables, drop `orders` before `products`. Even an empty referencing table prevents dropping or replacing the referenced table.

- Use `REFERENCES products` for the primary key or `REFERENCES products(sku)` for the unique text key. Source and target types must match. Both tables must be SQL-created.
- For a composite key, add a table constraint such as `FOREIGN KEY (site, item) REFERENCES stock(warehouse, product)`. Columns pair in the specified order. If any component is null, the row needs no match. Use `NOT NULL` on every component to require a match.
- Changes are checked against the resulting statement, including self-references, conflict updates and writes with `RETURNING`. A failed statement leaves prior transaction changes intact. Constraints are immediate. Cascading actions and deferred checks are unsupported.
- Opening a `.dbrx` file rebuilds reference counts after replaying its journal. Later writes update counts for affected rows only.

## Catalog metadata

Run these statements through `QuerySql` on a snapshot or transaction. Snapshots keep the schema they captured. Inside a write callback, the catalog includes changes staged by earlier statements. Use one statement per call.

```sql
SHOW TABLES;
DESCRIBE stock;
DESCRIBE SELECT product AS item, quantity FROM stock;
```

`SHOW TABLES` returns one `name` per user table or view in name order. `DESCRIBE` (also `DESC`) returns `column_name`, `column_type`, `null`, `key`, `default` and `extra`. For a table, `PRI` marks a primary key component and `UNI` marks a single-column unique constraint. Describing a query reports its output labels without executing the query. Direct projections of SQL table columns preserve their declared types. Computed fields, typed C# mappings and more complex views can have a null type when no declaration is available.

Use the read-only `information_schema` relations for filters, joins and aggregation. For example, list the fields of the stock table in their declared order.

```sql
SELECT column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_name = 'stock'
ORDER BY ordinal_position;
```

For a generated column, `is_generated` is `ALWAYS` and `generation_expression` has its expression. It is `NEVER` for every other column.

To find the columns of the composite key, join on both table and constraint names.

```sql
SELECT k.column_name, k.ordinal_position
FROM information_schema.table_constraints t
JOIN information_schema.key_column_usage k
  ON t.table_name = k.table_name AND t.constraint_name = k.constraint_name
WHERE t.table_name = 'stock' AND t.constraint_type = 'PRIMARY KEY'
ORDER BY k.ordinal_position;
```

| Relation in `information_schema` | Contents |
| --- | --- |
| `tables`, `views` | User tables and views, SQL insert support and stored view queries |
| `columns` | Field names, one-based ordinals, default SQL, nullability, declared types and numeric dimensions |
| `table_constraints`, `check_constraints` | Constraint identifiers, enforcement flags and check expressions |
| `key_column_usage`, `constraint_column_usage` | Local key positions and columns used by constraints, including referenced parent columns |
| `referential_constraints` | Foreign key names, parent key names and referential actions |
| `sequences` | Counter bounds, increment, cycle option and nullable last value |
| `schemata`, `character_sets` | Namespaces and character encoding |

The embedded catalog uses the name `reactivedb` and the user schema `main`. String comparisons on names are case-sensitive. Unquoted SQL identifiers are case-insensitive. ReactiveDB generates labels for unnamed constraints. Use explicit primary or unique constraint names when an application needs a stable identifier across renames.

## Sequences

A sequence is a named signed 64-bit counter. Execute each statement separately. Use `ExecuteReturningAsync` or `ExecuteReturningSignal` for the insert and the scalar `nextval` query. Both advance the counter.

```sql
CREATE SEQUENCE ticket_ids START WITH 10 INCREMENT BY 2;
CREATE TABLE tickets (id BIGINT PRIMARY KEY DEFAULT nextval('ticket_ids'), title TEXT);
INSERT INTO tickets (title) VALUES ('Printer'), ('Network') RETURNING id;
SELECT nextval('ticket_ids') AS reserved;
```

The insert returns 10 and 12. The final query reserves 14. Read `SELECT currval('ticket_ids') AS id` through `db.Current.QuerySql` to see 14 without advancing. A snapshot keeps its value across later writes. Reading before the first allocation fails. A read-only snapshot cannot advance a sequence.

Use a sequence in a projection to allocate a batch of IDs or generate keys while copying data. The first example reserves three IDs. The second inserts two tickets. Pass each statement to `ExecuteReturningAsync` separately.

```sql
SELECT nextval('ticket_ids') AS id, currval('ticket_ids') AS allocated, i AS position
FROM range(3) t(i);

INSERT INTO tickets
SELECT nextval('ticket_ids') AS id, title
FROM (VALUES ('Printer'), ('Network')) AS incoming(title)
RETURNING id, title;
```

- The first projection evaluates fields from left to right, so `id` and `allocated` match in each row. Sequence names must be string literals. You can combine calls with arithmetic, casts and other projected fields.
- Filtering and paging happen before ordinary output projection. If you sort by a generated ID, the sort needs a value for every qualifying row. Even with `LIMIT`, the counter advances for all those rows. The returned IDs reuse the generated sort values.
- `ExecuteReturningAsync` and `ExecuteReturningSignal` buffer the query results before publishing the write. A failed allocation rolls back the statement. Use `QuerySql` on a snapshot for ordinary reads.

- Ascending sequences default to 1 and descending sequences to −1. Set `MINVALUE`, `MAXVALUE` and `CYCLE` to wrap at a bound. The default is `NO CYCLE`, which raises an error on exhaustion.
- An omitted column uses its default. Explicit values leave the counter unchanged. Adding a generated column to an existing table assigns one value per stored row. Setting a default on an existing column affects future inserts.
- A single `nextval('ticket_ids')` or `currval('ticket_ids')` can also supply an individual field in a direct insert or an update assignment. For example, `INSERT INTO tickets VALUES (nextval('ticket_ids'), 'Scanner')` allocates a key explicitly. ReactiveDB evaluates these fields in destination column order for each row.
- In a `WriteAsync` callback, `tx.NextValue("ticket_ids")` advances the sequence. `tx.CurrentValue("ticket_ids")` reads the last allocated value, including earlier changes in the same transaction.
- Generated values commit with their transaction. Failed statements restore their previous counters. Deleting rows does not rewind a sequence. The journal and checkpoints preserve its state.
- Use `CREATE SEQUENCE IF NOT EXISTS` for repeated setup. Remove dependent defaults with `ALTER TABLE tickets ALTER COLUMN id DROP DEFAULT` before `DROP SEQUENCE IF EXISTS ticket_ids` or `CREATE OR REPLACE SEQUENCE ticket_ids`.

## Views

A view is a named, read-only query. The catalog stores its SQL and output names. Its rows come from the snapshot used for each query. Use `CREATE TABLE ... AS SELECT` to keep a separate copy of the results.

Pass each definition to `ExecuteSqlAsync` and read the results with `QuerySql`. This example uses the [stock table](#creating-tables).

```sql
CREATE VIEW IF NOT EXISTS reorder_list (site, item)
    AS SELECT warehouse, product FROM stock WHERE quantity = 0;
SELECT item FROM reorder_list WHERE site = 1;
CREATE OR REPLACE VIEW reorder_list (site, item)
    AS SELECT warehouse, product FROM stock WHERE quantity < 5;
ALTER VIEW reorder_list RENAME TO low_stock;
DROP VIEW IF EXISTS low_stock;
```

- View and table names share a case-insensitive namespace. View statements return zero affected rows. An explicit column list must have a distinct name for every output.
- Views can read other views, typed tables with SQL bindings, joins, grouped queries and common table expressions. Use them as sources for `INSERT ... SELECT` and `CREATE TABLE ... AS`. Write changes to the underlying tables. Recursive view definitions are rejected and nesting is limited to 64 views.
- A transaction sees its staged changes. A query created before another write retains its earlier inputs. Replacing a view leaves older snapshots usable.
- A file stores view definitions in its journal and checkpoint. Keep the schema registration for any underlying typed tables. A view needs no registration of its own.
- Definitions resolve source names when queried. Renaming or dropping a source does not rewrite dependent SQL. A view records the column names of its query when it is created. If those names change later, reading the view fails with an error until you replace the view. Views that an earlier release created without recorded names keep their output names by position until replacement.
- An unfiltered `SELECT * FROM table_name` view over a SQL table can use the underlying indexes directly when column names and positions match. More complex definitions evaluate their own query before the outer projection.

## Changing a table

Use `ALTER TABLE` on SQL-created tables. Each successful statement returns zero. The following migration adds a reorder threshold to the [stock table](#creating-tables), changes the default for future inserts and widens the quantity type. Run all three statements in one transaction so they commit together.

```csharp
using ReactiveDB;

var db = new Database();
await db.ExecuteSqlAsync("CREATE TABLE stock (quantity INTEGER)", CancellationToken.None);
await db.ExecuteSqlAsync("INSERT INTO stock VALUES (3)", CancellationToken.None);
await db.WriteAsync(static async (tx, token) =>
{
    await tx.ExecuteSqlAsync("ALTER TABLE stock ADD COLUMN IF NOT EXISTS reorder_at INTEGER DEFAULT 5", token);
    await tx.ExecuteSqlAsync("ALTER TABLE stock ALTER COLUMN reorder_at SET DEFAULT 10", token);
    await tx.ExecuteSqlAsync("ALTER TABLE stock ALTER COLUMN quantity SET DATA TYPE BIGINT USING quantity", token);
}, CancellationToken.None);
```

On the first run, existing rows receive 5. Later inserts that omit `reorder_at` receive 10. Prefer explicit column lists for inserts so new columns can use their defaults.

| Operation | Example |
| --- | --- |
| Rename a column | `ALTER TABLE stock RENAME COLUMN reorder_at TO threshold` |
| Require populated values | `ALTER TABLE stock ALTER COLUMN threshold SET NOT NULL` |
| Allow nulls again | `ALTER TABLE stock ALTER COLUMN threshold DROP NOT NULL` |
| Remove a default | `ALTER TABLE stock ALTER COLUMN threshold DROP DEFAULT` |
| Convert existing values | `ALTER TABLE stock ALTER COLUMN cost TYPE DECIMAL(12,2) USING cost * 1.05` |
| Remove a column | `ALTER TABLE stock DROP COLUMN IF EXISTS threshold` |
| Rename a table | `ALTER TABLE stock RENAME TO inventory` |

Add a key to an unkeyed table with `ALTER TABLE customers ADD CONSTRAINT customer_pk PRIMARY KEY (id)`. Use `ADD UNIQUE (email)` for an unnamed unique key or `ADD CONSTRAINT email_key UNIQUE (email)` to give it a name. Remove a named key with `DROP CONSTRAINT email_key`. Existing rows must satisfy the new constraints. A referenced key must remain valid for all dependent tables.

Renames update affected foreign keys, checks and indexes. Default changes and renames share existing in-memory rows. Setting `NOT NULL` checks the column first. Adding, dropping and converting columns rebuilds the rows and indexes. An invalid conversion or duplicate key prevents publication of the entire statement. A captured snapshot keeps the old schema. File transactions journal the full changed tables, so allow space for a replacement copy.

## Indexes

Use a named index for repeated equality lookups on SQL-created tables. Pass each definition to `ExecuteSqlAsync`. The following example uses the [stock table](#creating-tables).

```sql
CREATE INDEX IF NOT EXISTS stock_product ON stock(product);
SELECT warehouse, quantity FROM stock WHERE product = 'Notebook';
CREATE UNIQUE INDEX stock_sku ON stock(sku);
SELECT product FROM stock WHERE sku = 'NB';
DROP INDEX stock_sku;
DROP INDEX IF EXISTS stock_product;
```

- Index names are case-insensitive and shared across the database. Dropping or replacing a table releases its index names. Creating or dropping an index returns zero affected rows. A failed build leaves the previous schema intact.
- A unique index checks existing and future rows. Indexing `sku` above requires a non-null SKU to be unique across warehouses. Omit that index when the same SKU may occur in several warehouses. Use `ON CONFLICT (sku)` to target the new key while the index exists.
- Point lookups use primary, unique or non-unique indexes. For a composite index, supply one equality per column joined by `AND`, in any order. For example, `WHERE product = 'Notebook' AND warehouse = 1` uses the composite primary key. Additional simple conjuncts such as `quantity > 0` or `sku IS NOT NULL` remain residual predicates. When several indexes apply, the smallest exact candidate set is used. The query engine still evaluates the predicate on candidates. See [query optimization](query-optimization.md) and `ANALYZE`.
- Unsupported lookup shapes, including ranges, partial keys, disjunctions and approximate numeric comparisons, use ordinary scans. Only simple named columns can be indexed. Use `ORDER BY` for deterministic row order.
- Indexes add memory and write costs. Changes are private to the transaction until commit. Existing snapshots retain their earlier indexes and rows. A `.dbrx` file stores the declarations and rebuilds indexes on recovery.

## SQL writes

Use `ExecuteSqlAsync` on a `Database`, `DatabaseFile` or active `DatabaseTransaction`. Pass one statement per call. A database or file commits on success. A transaction stages the change until its callback completes successfully. Let a failure propagate out of the callback to roll back the entire group.

```sql
INSERT INTO sales VALUES (4, 'West', 15.50);
INSERT OR IGNORE INTO sales (id, region, amount) VALUES (4, 'West', 15.50);
INSERT OR REPLACE INTO sales BY NAME SELECT 'North' AS region, 5 AS id, 9.25 AS amount;
UPDATE sales SET amount = amount + 1 WHERE region = 'West';
DELETE FROM sales WHERE amount < 10;
TRUNCATE TABLE sales;
DROP TABLE sales;
```

- SQL-created tables already have column mappings. For a typed table created with `tx.Create`, use `WithColumn` for each readable column and `WithRowFactory` to construct rows for inserts and updates. Include the key and all fields you want to preserve. Register the same mapping when reopening a file.
- An insert takes a finite query such as `VALUES`, `SELECT` or `WITH`. By default or with `BY POSITION`, supply values in column registration order. An explicit list maps positions to the listed names. Positional inserts allow repeated source labels and expressions. The source must return one column for each target position, even when it returns no rows. `BY NAME` matches query labels to columns. Names are case-insensitive. Missing columns are passed as null. Check the CLR types in your factory, particularly for 64-bit series values and decimal arithmetic.
- A plain insert rejects the batch on a duplicate key. `OR IGNORE` skips existing keys and later duplicates. `OR REPLACE` replaces complete rows. The result counts accepted input rows, including replacements. The engine buffers the input before writing.
- Assignments in one update read the original row. Updates and deletes return the number of matching rows. For a single table, omitting `WHERE` affects every row. Truncation removes all rows and retains the table. Dropping removes the table and returns zero.
- Statement cancellation reaches exact spatial evaluation, regular-expression matching (including `SIMILAR TO`), string formatting and `sleep_ms` during `UPDATE`, `DELETE`, `MERGE` and `INSERT ... SELECT`.
- `ExecuteSqlSignal` is cold. Complete any subscription on a transaction before leaving its callback. A successful transaction-local signal reports staged changes.

### Named queries in writes

Start an `INSERT`, `UPDATE`, `DELETE` or `MERGE` with `WITH` to give a source query a name. The names exist only during the statement. A local name takes precedence when reading, and the write destination remains a catalog table. Later definitions can refer to earlier ones. Use `WITH RECURSIVE` for a [seed and a repeating step](#recursive-queries).

For example, create a table and populate three rows. Run each statement separately with `ExecuteSqlAsync`.

```sql
CREATE TABLE items (id INT PRIMARY KEY, qty INT);
WITH RECURSIVE numbers(n) AS (
    SELECT 1 UNION ALL SELECT n + 1 FROM numbers WHERE n < 3
)
INSERT INTO items SELECT n, n * 10 FROM numbers;
```

Use `ExecuteReturningAsync` or `ExecuteReturningSignal` to apply two adjustments. The filter checks for a matching input before the assignment runs. The scalar query uses the original target row through the qualified name `t.id`.

```sql
WITH changes(id, delta) AS MATERIALIZED (VALUES (1, 4), (2, 6))
UPDATE items AS t
SET qty = qty + (SELECT delta FROM changes AS c WHERE c.id = t.id)
WHERE EXISTS (SELECT id FROM changes AS s WHERE s.id = t.id)
RETURNING id, qty;
```

The updated quantities are 14 and 26. Row 3 keeps its original quantity of 30. A scalar subquery with no rows produces `NULL`. More than one row fails the statement. For a unique source key, [a joined update](#joining-a-write-to-another-source) can perform the same adjustment with a single lookup per target.

For a deletion, use a membership test to select target rows. This statement removes item 3 and returns its original values.

```sql
WITH retired(id) AS (VALUES (3))
DELETE FROM items WHERE id IN (SELECT id FROM retired) RETURNING id, qty;
```

A nonrecursive definition is materialized on first use by default. `AS MATERIALIZED` explicitly shares that result across references. `AS NOT MATERIALIZED` allows independent reads of a pure input. ReactiveDB shares an ordinary definition when it detects a volatile operation such as `nextval` or a volatile application function. References within the same query then see the same generated values. The first read buffers the entire shared result, even with an outer `LIMIT`.

### Collecting a subquery into an array

Use `ARRAY` with a single-column query. Each matching row contributes one
element, including nulls. Use an inner `ORDER BY` for a defined element order.
An empty input returns an empty list. When the column has a known SQL type,
the list retains that element type even when no rows match.

```sql
SELECT a.i, ARRAY(SELECT b.j FROM range(3) b(j)
                  WHERE b.j < a.i ORDER BY b.j) AS earlier
FROM range(3) a(i) ORDER BY a.i
```

The three arrays are `[]`, `[0]` and `[0, 1]`. Each array is held in memory.
Limit the inner result when working with long device histories.

### Joining a write to another source

Use a table, view, table function or parenthesized query as the source. Give the inputs different aliases and qualify any column names they share. For example, apply price adjustments and then remove cancelled orders. Run each statement separately with `ExecuteReturningAsync` or `ExecuteReturningSignal`.

```sql
UPDATE sales AS t SET amount = t.amount + s.delta
FROM (VALUES (1, 2), (2, 5)) AS s(id, delta)
WHERE t.id = s.id RETURNING id, amount;

DELETE FROM sales AS t
USING (VALUES (2), (4)) AS cancelled(id)
WHERE t.id = cancelled.id RETURNING t.id, t.amount;
```

The engine reads the source before changing the target. Each target row changes at most once. An update uses the first matching source row, so make the key unique or order the source query to break ties. `RETURNING` projects the updated or deleted target rows. **Without a WHERE clause, any nonempty source matches every target row.** An empty source changes nothing.

A direct equality predicate builds a lookup on the source. Use `IS NOT DISTINCT FROM` to match two null keys. Other predicates scan the buffered source for each target row. To combine multiple sources, put their join inside a derived query.

### Merging rows

Use `MERGE INTO` when one input batch can require several different actions. This example treats a zero quantity as a cancellation and ignores cancellations for unknown products.

```sql
CREATE TABLE inventory (id INT PRIMARY KEY, quantity INT DEFAULT 0);
INSERT INTO inventory VALUES (1, 4), (2, 7);

MERGE INTO inventory AS t
USING (VALUES (1, 0), (2, 5), (3, 8), (4, 0)) AS s(id, quantity)
ON t.id = s.id
WHEN MATCHED AND s.quantity = 0 THEN DELETE
WHEN MATCHED THEN UPDATE SET quantity = s.quantity
WHEN NOT MATCHED AND s.quantity > 0 THEN INSERT BY NAME
RETURNING merge_action, id, quantity;
```

Run the first two statements separately with `ExecuteSqlAsync`. Use `ExecuteReturningAsync` or `ExecuteReturningSignal` for the merge. Expect the following rows in any order.

| merge_action | id | quantity |
| --- | ---: | ---: |
| DELETE | 1 | 4 |
| UPDATE | 2 | 5 |
| INSERT | 3 | 8 |

Use `ExecuteSqlAsync` or `ExecuteSqlSignal` without `RETURNING` for just the count. The example changes three rows. The engine buffers one named or derived source, matches the original target rows and evaluates eligible clauses in order. The first applicable clause wins for each pair. A skipped match still counts as a match for deciding which rows are missing.

- Replace `ON t.id = s.id` with `USING (id)` for a shared key. Several names in the list require all keys to match. Use `IS NOT DISTINCT FROM` for null-safe comparison.
- `WHEN MATCHED` supports `UPDATE`, `UPDATE SET`, `DELETE` or `DO NOTHING`. A bare update maps source columns by name, as does `UPDATE BY NAME`. `UPDATE BY POSITION` explicitly maps their positions.
- `WHEN NOT MATCHED` and `WHEN NOT MATCHED BY TARGET` see only the source. Use `INSERT` or `INSERT BY NAME` to map column names, `INSERT BY POSITION` to map positions, `INSERT (id) VALUES (s.id)`, `INSERT DEFAULT VALUES` or `DO NOTHING`.
- `WHEN NOT MATCHED BY SOURCE` sees only the target. Use `UPDATE SET`, `DELETE` or `DO NOTHING`. **Use deletion here only with a complete source snapshot.** An empty source makes every target row eligible.
- Place conditions before the unconditional clause for each category. If two source rows would change the same target, or a constraint fails, the entire merge fails. Deduplicate the source or refine the match condition before retrying.

### Insert conflicts

Use `ON CONFLICT DO NOTHING` to keep existing rows or `DO UPDATE SET` to change specific columns. Both forms work with query input and literal rows.

```sql
INSERT INTO sales VALUES (4, 'West', 15.50) ON CONFLICT DO NOTHING;

INSERT INTO sales VALUES (4, 'West', 18.50), (6, 'North', 3.50)
ON CONFLICT (id) DO UPDATE SET amount = excluded.amount
WHERE excluded.amount > sales.amount;
```

In the second statement the new order 6 is inserted even if order 4 fails the condition. A conflicting row contributes to the affected count only when its condition evaluates to true. Unqualified columns and `sales.amount` read the stored row. `excluded.amount` reads the incoming row. All assignments see the original values.

On SQL-created tables, `OR IGNORE` and untargeted `ON CONFLICT DO NOTHING` skip conflicts on any primary or unique key. A target such as `ON CONFLICT (warehouse, sku)` handles just that key. Other constraints still apply. When several keys are declared, specify the target for `DO UPDATE`. The `OR REPLACE` shortcut requires an unambiguous key. Named unique indexes participate in conflict handling alongside declared keys.

On typed tables the key selector determines conflicts. For an explicit target on a typed table, use `WithKeyColumn` in place of `WithColumn` for each component of that same key. The target must name the complete set in any order. Omitting the target works with existing definitions.

For repeated input keys, only the first proposal for a key is considered. A change to an occupied key aborts the statement. Choose either a prefix such as `OR IGNORE` or an `ON CONFLICT` clause per statement.

### Returning rows from a write

Use `ExecuteReturningAsync` or `ExecuteReturningSignal` on a database, file or transaction with a trailing `RETURNING` clause. Choose a wildcard, mapped columns, or scalar expressions with labels. `AS` before a label is optional.

```sql
INSERT INTO sales VALUES (7, 'East', 10.00) RETURNING *;
UPDATE sales SET amount = amount + 2 WHERE id = 7 RETURNING sales.id, amount * 2 AS doubled;
DELETE FROM sales WHERE id = 7 RETURNING id, region, amount;
```

Inserts and updates return the resulting values. Deletes return the original values. An ignored key or a conflict update rejected by its condition contributes no row. Empty results are valid. Use a returned key to identify rows because update and delete order is unspecified.

The engine evaluates projections before publishing the write. A conversion error aborts the statement even if earlier rows converted successfully. Database and file calls expose the results after commit. Transaction calls expose staged results which can still be rolled back by the enclosing callback. Stopping observation after commit leaves the write in place.

The output list uses memory proportional to the number of rows and selected columns. Each row supports case-insensitive field lookup. A reactive subscription executes the full statement even when the observer reads only the first result.

## Type conversions

Use `CAST(value AS type)` or `value::type` for strict conversion. Invalid values and out-of-range integers raise `FormatException` during evaluation. `TRY_CAST(value AS type)` returns null for conversion failures. All forms preserve null. An unknown type or invalid precision fails during query binding, even in `TRY_CAST`.

`CHAR(n)` and `VARCHAR(n)` accept a positive length annotation in casts and column declarations. Neither truncates nor pads text.

```sql
SELECT SUM(TRY_CAST(amount AS DECIMAL(9, 2))) AS total
FROM (VALUES ('12.345'), ('invalid'), ('4.50')) t(amount)
```

The query returns 16.85. The sum ignores the null produced by the invalid amount.

| Targets | Representation and limits |
| --- | --- |
| `TINYINT`, `SMALLINT`, `INTEGER`, `BIGINT` | Signed 8, 16, 32 and 64-bit integers. Prefix each name with `U` for its unsigned counterpart. |
| `FLOAT`, `REAL`, `DOUBLE` | Single or double precision floating point. When converting to an integer, midpoint ties round to even. |
| `DECIMAL(p,s)`, `NUMERIC(p,s)` | Exact fixed point, precision 1 through 38 and scale 0 through precision. Defaults to `DECIMAL(18,3)`. Specifying only precision sets scale to zero. Scale reduction rounds midpoint ties away from zero before checking precision. Results use CLR `decimal` when both coefficient and scale fit; otherwise they are [`ExactDecimal`](#exact-decimal-values) values. |
| `BOOLEAN`, `BOOL` | True or false. Numeric zero converts to false. Text accepts true, false, t, f, 1 and 0. |
| `VARCHAR`, `TEXT`, `STRING` | Invariant text, including lowercase Boolean values. |
| `DATE`, `TIME`, `TIMESTAMP` | `DateOnly`, `TimeOnly` and unzoned `DateTime`. Use ISO calendar dates and 24-hour times with up to six fractional digits. |
| `INTERVAL` | [`Interval`](Intervals.md) keeps signed months, days and microseconds independently. Use `INTERVAL '1 month 2 days 03:00:00'` or cast text with `TRY_CAST` to return null for invalid input. |
| `UUID` | `Guid` values. |

### Exact decimal values

`ExactDecimal` holds a DECIMAL value of up to 38 digits that CLR `decimal` cannot hold, such as 38 significant digits or a scale above 28. Query results and Parquet reads return it for those values. Pass it as a SQL parameter, an inserted value or a `Parquet.WriteFieldsAsync` decimal value.

- `Coefficient` is the signed `Int128` unscaled value and `Scale` is the number of fractional digits. The value is `Coefficient × 10^-Scale`.
- The constructor requires a scale from 0 through 38 and a coefficient magnitude below 10^38. It throws `ArgumentOutOfRangeException` otherwise.
- `Precision` is the smallest DECIMAL precision that holds the value at its scale. `MaximumPrecision` is 38.
- `Parse` and `TryParse` read invariant text with an optional sign, fraction and exponent, such as `-12.50` or `1.25E3`. They never round. Text that needs more than 38 digits or a scale above 38 fails.
- `ToString` writes the exact digits with invariant culture and exactly `Scale` fractional digits.
- The explicit conversion from `decimal`, or `FromDecimal`, keeps the digits and scale. The explicit conversion to `decimal`, or `ToDecimal`, drops only trailing fractional zeros and throws `OverflowException` when no `decimal` holds the value exactly.
- Equality compares coefficient and scale, so `1.0` and `1.00` are different values. SQL comparisons and keys compare numerically.

```csharp
using ReactiveDB;

var database = new Database();
var total = ExactDecimal.Parse("12345678901234567890123456789012345.678");
var row = await SqlParameters.Prepare("SELECT ? + 0.001 AS total").Bind(total)
    .Query(database.Current, CancellationToken.None).SingleAsync();
var sum = (ExactDecimal)row["total"]!;
Console.WriteLine(sum); // 12345678901234567890123456789012345.679
```

Existing `.dbrx` decimal cells remain readable. Files using decimal declarations or values beyond the old 28-digit limit require a reader with exact decimal support.

Typed literals such as `DATE '2024-02-29'` and `TIMESTAMP '2024-02-29 12:30:00'` can appear in scalar expressions. For example, `SELECT TIMESTAMP '2024-02-29 12:30:00'::DATE AS day` extracts the calendar date.

## Conditional expressions

Use a simple `CASE` to compare one value against several alternatives. A searched `CASE` tests each `WHEN` predicate in order. The first true match selects the result. A missing `ELSE` returns null when nothing matches. Use `WHEN x IS NULL` to detect a null input because `CASE x WHEN NULL` never matches.

```sql
SELECT i,
       CASE i WHEN 0 THEN 'zero' WHEN 1 THEN 'one' ELSE 'many' END AS label,
       CASE WHEN i = 0 THEN NULL ELSE 12 // i END AS quotient,
       IF(i % 2 = 0, 'even', 'odd') AS parity,
       i BETWEEN 1 AND 2 AS in_range
FROM range(4) t(i)
ORDER BY i
```

`IF(condition, yes, no)` selects the second argument when the condition is true and the third when it is false or unknown. Scalar branches evaluate lazily, so the expression above avoids division by zero. Aggregate calls still accumulate before the group is projected. Use `FILTER` to control which rows reach an aggregate.

`CASE`, `IF`, `COALESCE` and `IFNULL` resolve a common result type when the alternatives have known declarations. For example, `IF(TRUE, 1, 2::BIGINT)` returns a 64-bit integer. Even an empty input retains this type in `DESCRIBE`. Only selected alternatives are converted. Cast expressions explicitly when their types are unknown or incompatible.

`IFNULL(value, fallback)` evaluates the fallback only when the value is null. `COALESCE` accepts any positive number of arguments and stops at the first non-null value. `NULLIF(a, b)` returns null for equal inputs and otherwise returns `a`, retaining its declared type.

Boolean expressions in projections and function arguments preserve null as unknown. For example, `SELECT COALESCE(NULL = 1, FALSE) AS known` returns false.

## Expressions and aggregation

- Scalar projections, aggregate arguments and operands in `WHERE` and `HAVING` support parentheses, unary signs, `+`, `-`, `*`, `/`, `//`, `%` and `||`. Division with `/` returns a double. With integer operands `//` truncates toward zero. Expressions can use `ABS`, `LOWER`, `UPPER`, `TRIM`, `LENGTH`, `CONCAT`, `NULLIF` and `COALESCE`. Length counts Unicode code points. Concatenation with `||` propagates nulls while `CONCAT` skips them.
- For example, `SELECT i % 2 AS parity, SUM(i * i) AS squares FROM range(5) t(i) GROUP BY ALL ORDER BY parity` returns 20 for even values and 10 for odd values. Use a projected alias in `ORDER BY`. Use `HAVING ABS(SUM(i * i)) > 10` to filter groups by a computed aggregate. The `SELECT` list can combine completed aggregates with scalar functions, arithmetic and grouping keys. For example, `SELECT SUM(i) / COUNT(*) AS mean FROM range(5) t(i)` returns 2. Identical reduction calls share one accumulator across projections and `HAVING`. Each scalar expression has a 256-term parsing limit shared with embedded predicates. Numeric promotion follows the supported CLR types, and `NULLIF` uses the same comparison as `WHERE` for non-null values.
- SQL supports column lists, wildcards, compound WHERE predicates, grouped and global aggregation, HAVING, multiple sort keys, LIMIT and independent OFFSET. Use `COUNT(*)`, `COUNT(column)`, `SUM`, `AVG`, `MIN`, `MAX`, optional DISTINCT arguments and AS aliases for aggregates. Numeric sums and averages use decimal arithmetic. Multiple grouping columns and `GROUP BY ALL` use structural grouping. Grouping buffers one state per group, with additional sets for distinct reductions.
- Use `COUNT()` or `COUNT(*)` to count rows. A FILTER clause applies to one aggregate. For example, `SELECT COUNT() FILTER (WHERE i % 2 = 0) AS evens, SUM(i) FILTER (i % 2 = 1) AS odd_total FROM range(5) t(i)` returns 3 and 4. A false or unknown predicate skips the input for that aggregate. The group remains visible even when none of its rows qualify.
- `FIRST` (also `ARBITRARY`), `LAST` and `LIST` (also `ARRAY_AGG`) retain nulls in input order. `ANY_VALUE` selects the first non-null value. Lists buffer accepted inputs and expose an `IReadOnlyList<object?>`. Use an `ORDER BY` inside a call to control its input order.
- `BOOL_AND` and `BOOL_OR` accept Boolean columns and predicates. Both ignore unknown results. These aggregate functions return null when there are no accepted values, except for counts, which return zero.
- Comparisons use binary UTF-8 ordering for strings and decimal conversion for numeric values. NULL comparisons do not match. Use `IS NULL` or `IS NOT NULL`. Null sort keys are last. Sorting buffers qualifying rows.

## Grouping sets and subtotals

Use `GROUPING SETS` to calculate several summaries in one scan. Each parenthesized list defines one grouping. The empty list `()` requests a grand total. Repeated lists produce repeated results.

```sql
SELECT region, product, SUM(amount) AS revenue,
       GROUPING_ID(region, product) AS level_id
FROM (VALUES ('East', 'A', 10), ('East', NULL, 5), ('West', 'B', 20))
     sales(region, product, amount)
GROUP BY GROUPING SETS ((region, product), (region), ())
ORDER BY level_id, region, product;
```

| region | product | revenue | level_id |
| --- | --- | ---: | ---: |
| East | A | 10 | 0 |
| East | NULL | 5 | 0 |
| West | B | 20 | 0 |
| East | NULL | 15 | 1 |
| West | NULL | 20 | 1 |
| NULL | NULL | 35 | 3 |

The two East rows with a null product mean different things. A level of 0 means a sale had a missing product. A level of 1 means the row covers all products in East.

- `ROLLUP(region, product)` produces the three levels above. With `ROLLUP((region, product), month)`, region and product are removed together.
- `CUBE(region, product)` also calculates totals by product across all regions. Their level is 2.
- `GROUP BY region, ROLLUP(product)` keeps region in every group. Comma-separated factors combine all their alternatives.
- `GROUPING` and `GROUPING_ID` return a signed 64-bit integer. Each omitted expression sets a bit. The final argument uses the lowest bit. Omit the arguments to use all grouping keys in declaration order. Use `HAVING GROUPING(product) = 1` to keep rows that summarize products.
- Each empty grouping set emits one row even when the input is empty. Counts are zero and sums are null. The implementation supports up to 63 arguments per grouping function, 64 levels of grouping syntax and 65,535 expanded grouping sets.

### Typed async summaries

Pass one key selector per grouping to `AggregateBySets`. A null selector requests a grand total, with a default key and its own set index. The seed factory runs independently for every group.

```csharp
using ReactiveDB;

string[] data = ["Ax", "ax", "Ay"];
Func<string, string>?[] selectors = [static row => row, static row => row[..1], null];
var summaries = data.ToAsyncEnumerable().AggregateBySets(
    selectors, static () => 0, static (count, _) => count + 1,
    StringComparer.OrdinalIgnoreCase, CancellationToken.None);

await foreach (var (setIndex, key, count) in summaries)
{
    Console.WriteLine($"{setIndex} {key ?? "All"} {count}");
}
```

Set 0 counts each distinct code, set 1 counts by first letter, and set 2 counts all three rows. The operator copies the selectors at query creation and creates fresh accumulators for every enumeration.

## Distribution statistics

- [Entropy](Entropy.md) measures the distribution of distinct values in bits.
- [Skewness and kurtosis](Moments.md) describe asymmetry and tail weight.
- [Median absolute deviation](Mad.md) measures spread using numeric values, dates, timestamps or times.

```sql
SELECT mad(observed_at) AS spread
FROM (VALUES (DATE '2024-02-28'), (DATE '2024-03-01')) t(observed_at);
```

The result is an interval of one day. The middle of these dates is February 29 and each observation is one day away.

## Histograms

`histogram(value)` returns an ordered map with one unsigned 64-bit count per distinct non-null value. Use `map_keys`, `map_values` or bracket access to read the result. An empty group or a group with only null observations returns null.

```sql
SELECT histogram(v) AS frequencies,
       histogram(v, [2,4,8]) AS ranges,
       histogram_exact(v, [2,4,8]) AS matches
FROM (VALUES (1),(2),(2),(4),(7),(NULL)) t(v);
```

The range counts are `[3,1,1]`. Each observation goes into the first bin whose upper bound is greater than or equal to it. Exact matching gives `[2,1,0,2]`. The final bucket contains 1 and 7 because neither matches a requested key.

Boundaries are sorted and deduplicated. Use one boundary list per group. The first qualifying non-null observation supplies that list. Null lists and null boundaries are invalid. The result includes empty bins and appends a catch-all key only when needed. For integers this key is the type maximum, for floating-point numbers it is positive infinity, and for text it is the empty string. `is_histogram_other_bin(key)` recognizes the reserved value. Decimals use an inferred 28-digit domain, and date and time keys use their .NET maxima. Boolean, UUID and interval values have no catch-all key and cause an error if one is needed. A requested key that collides with a populated catch-all bucket causes an error.

For a single list, use `list_histogram(items)`, `list_aggregate(items, 'histogram', boundaries)` or `list_aggregate(items, 'histogram_exact', keys)`. Grouped queries support `DISTINCT`, `FILTER` and window frames.

## Ordered aggregates and text summaries

Place `ORDER BY` after the final argument inside an aggregate. Each call can use its own keys, direction, null placement and filter. The outer `ORDER BY` controls the order of the result groups.

```sql
SELECT region,
       FIRST(name ORDER BY amount DESC, name) AS leader,
       STRING_AGG(name, ', ' ORDER BY name) FILTER (amount > 0) AS sellers
FROM (VALUES ('East', 'Sam', 12), ('East', 'Jo', 8), ('West', 'Lee', 7))
     AS sales(region, name, amount)
GROUP BY region
ORDER BY region
```

The East row lists Sam as the leader and `Jo, Sam` as the sellers. `STRING_AGG`, `GROUP_CONCAT` and `LISTAGG` skip null inputs and use a comma by default. Supply a literal separator to override it. A null separator or no accepted values produces null.

When keys tie, the original input order decides the result. Include a unique final sort key for deterministic output over unordered inputs. With `DISTINCT`, repeat the input expression as the sort key. Ordered `FIRST`, `LAST` and `ANY_VALUE` retain a single candidate per group. Ordered lists and text summaries buffer accepted values and their keys. Distinct reductions also retain a set of seen values. Order-insensitive reductions validate the sort clause and skip sorting.

## Window functions

Use a window to compare rows while keeping each input row. This example returns the two highest scores in each team and shows the preceding score, including the first row's null predecessor.

```sql
SELECT team, score,
       ROW_NUMBER() OVER (PARTITION BY team ORDER BY score DESC) AS place,
       LAG(score) OVER (PARTITION BY team ORDER BY score DESC) AS previous
FROM (VALUES ('a', 7), ('b', 4), ('a', 9), ('a', 2)) t(team, score)
QUALIFY place <= 2
ORDER BY team, place
```

- `WHERE` filters inputs before window evaluation. `QUALIFY` filters projected values after evaluation and before final ordering and pagination. Use projected names in both `QUALIFY` and the final `ORDER BY`. A window call written directly inside `QUALIFY` is not supported.
- `ROW_NUMBER` numbers individual rows. `RANK` leaves gaps after ties and `DENSE_RANK` counts distinct peer groups. `PERCENT_RANK` and `CUME_DIST` return fractions. `NTILE(n)` splits each partition into buckets, giving larger buckets the earliest numbers.
- `LAG(value, offset, fallback)` and `LEAD(value, offset, fallback)` look backward and forward. The offset defaults to one. The fallback defaults to null and applies only outside the partition. Use nonnegative integer literals for offsets and positive integer literals for bucket counts and ordinals.
- `FIRST_VALUE`, `LAST_VALUE` and `NTH_VALUE(value, n)` default to the frame from the partition start through all peers of the current row. Without ordering the frame covers the whole partition. Positions start at one.
- Window queries buffer filtered input in memory. Identical window specifications reuse sorted indices. Ties preserve input order within the window. Add a unique final window key for deterministic row numbers across different input orders.
- Use standalone window calls in the select list. To rank grouped results, put the grouping in a derived table. For date and timestamp ordering keys, see [calendar offsets in RANGE frames](window-calendar-interval.md).

### Named windows and null handling

Define a window after `WHERE` and before `QUALIFY`. The following example finds the previous known reading and calculates the average of the adjacent rows, excluding the current reading.

```sql
SELECT id, reading,
       LAG(reading IGNORE NULLS) OVER readings AS previous_known,
       AVG(reading) OVER (
           readings ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE CURRENT ROW
       ) AS adjacent_average
FROM (VALUES (1, 10), (2, NULL), (3, 14), (4, 20)) t(id, reading)
WINDOW readings AS (ORDER BY id)
ORDER BY id
```

At row 2 the adjacent average is 12. At row 3 the previous known value is 10. Without `IGNORE NULLS`, the previous value at row 3 is null.

- Use `OVER name` to reuse a complete window. Definitions are case-insensitive and local to the query. An unframed definition can supply a base for a later definition or an inline `OVER (name ...)`. Add an order if the base has none, or add a frame. A derived window cannot replace the partition or override an existing ordering.
- Use `IGNORE NULLS` or `RESPECT NULLS` inside `LAG`, `LEAD`, `FIRST_VALUE`, `LAST_VALUE` and `NTH_VALUE`, after the last argument. The default is `RESPECT NULLS`. An offset of zero reads the current cell. Non-null offsets count only eligible values within the partition, and a fallback applies when too few eligible values remain.
- Add an exclusion to an explicit frame to change the inputs to aggregates and frame value functions. It does not change ranking or offset positions.

| Exclusion | Rows removed from the frame |
| --- | --- |
| `EXCLUDE CURRENT ROW` | Only the current row |
| `EXCLUDE GROUP` | The current row and its ordering peers |
| `EXCLUDE TIES` | All ordering peers except the current row |
| `EXCLUDE NO OTHERS` | None, the default |

### Moving aggregates and frames

Use an aggregate with `OVER` to return one result per input row. The example below calculates a running total, an average over the latest three rows and the number of positive values in that same frame.

```sql
SELECT i,
       SUM(i) OVER (ORDER BY i) AS running,
       AVG(i) OVER (ORDER BY i ROWS 2 PRECEDING) AS moving_mean,
       COUNT(*) FILTER (WHERE i > 0) OVER (
           ORDER BY i ROWS BETWEEN 2 PRECEDING AND CURRENT ROW
       ) AS positives
FROM range(5) t(i)
ORDER BY i
```

At `i = 3` the running total is 6, the moving mean is 2 and the positive count is 3. An empty frame returns zero for counts and entropy and null for the other aggregates. The aggregate accepts the same arguments, `DISTINCT`, local ordering and `FILTER` as a grouped reduction. A filter changes which values enter the aggregate while preserving the frame boundaries.

| Frame | Meaning of `1 PRECEDING` |
| --- | --- |
| `ROWS` | One physical row earlier in window order |
| `GROUPS` | The preceding group of rows tied on every ordering key |
| `RANGE` | One numeric unit earlier in window order, including ties |

Use nonnegative integer offsets with `PRECEDING` or `FOLLOWING`. A single starting bound implies an end of `CURRENT ROW`. To include the entire partition even when sorting, use `ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING`. For `RANGE` with a nonzero distance, supply one numeric ordering key. Null keys form a peer group. For `GROUPS` and `RANGE`, `CURRENT ROW` includes all peers.

Moving `COUNT`, `SUM` and `AVG` without `DISTINCT` update their state as rows enter and leave. Other aggregates can rescan a frame when its start moves. Use a narrow frame when collecting lists or text for many rows.

## Joins and set operations

Use `ON` to relate columns with different names or apply conditions to candidate pairs.

```sql
SELECT o.id, o.amount, d.rate
FROM (VALUES (1, 100), (2, 15)) AS o(id, amount)
LEFT JOIN (VALUES (1, 10), (2, 2)) AS d(order_id, rate)
    ON o.id = d.order_id AND d.rate >= 5
ORDER BY o.id
```

This query returns `(1, 100, 10)` and `(2, 15, NULL)`. Moving the rate condition to `WHERE` removes the second row because filtering happens after the join.

- Use `INNER JOIN` or `JOIN` for matching pairs. `LEFT`, `RIGHT` and `FULL` retain unmatched rows on the specified sides. `SEMI` returns each matching left row once, and `ANTI` returns each nonmatching left row. `CROSS JOIN` returns every pair without a condition.
- For shared keys use `USING (store_id)` or `USING (region, store_id)`. Each key appears once in `SELECT *`. `NATURAL JOIN` uses every common name and requires at least one. An explicit key list keeps schema changes from silently changing the match criteria.
- Use `a.*` to expand one input or `a.id AS left_id, b.id AS right_id` to name both copies. Aliases hide original table names. Qualify ambiguous inputs. When a join wildcard includes the same label twice, the second label gets a numeric suffix such as `id_1`.
- Direct column equality, `IS NOT DISTINCT FROM`, `NATURAL JOIN` and `USING` build a hash index on the right input. Ordinary keys containing null never match. Use `ON a.id IS NOT DISTINCT FROM b.id` to match two nulls. Numeric keys use decimal comparison across supported numeric types.
- Other `ON` expressions buffer the right input and may compare every pair. This includes compound conditions and inequalities. Use explicit aliases when joining a source to itself.

In a chain, each join uses the result of the preceding joins. Place filtering, grouping and ordering after the last join. This example finds the two IDs shared by all three inputs, 0 and 1.

```sql
SELECT id
FROM range(4) a(id)
JOIN range(3) b(id) USING (id)
JOIN range(2) c(id) USING (id)
ORDER BY id
```

### Ordered joins

Use `ASOF JOIN` to select one right row for each matching left row. For example, match each reading to the latest calibration of the same sensor.

```sql
SELECT r.sensor, r.tick, c.offset_value
FROM (VALUES ('a', 4), ('a', 9), ('b', 3)) r(sensor, tick)
ASOF LEFT JOIN (VALUES ('a', 2, 10), ('a', 7, 12)) c(sensor, tick, offset_value)
ON r.sensor = c.sensor AND r.tick >= c.tick
ORDER BY r.sensor, r.tick;
```

This returns offsets of 10 and 12 for sensor a and a null for sensor b. With matching column names, `USING (sensor, tick)` compares the last column with `>=` and preceding columns with `=`.

| Condition | Right value selected | C# match |
| --- | --- | --- |
| `l.t >= r.t` | Latest at or before | `AtOrBefore` |
| `l.t > r.t` | Latest before | `Before` |
| `l.t <= r.t` | Earliest at or after | `AtOrAfter` |
| `l.t < r.t` | Earliest after | `After` |

The right input is indexed once per enumeration. Equal times select the first eligible right row in the right input's encounter order, in every direction. `VALUES` lists and derived tables with `ORDER BY` have a defined encounter order. Tables, views and other inputs without `ORDER BY` promise no row order, so the winner among their tied rows is unspecified. To choose one deterministically, order the right input by the time and a complete tie breaker, for example `(SELECT * FROM quotes ORDER BY tick, seq DESC) q`, or deduplicate it first. Null times never match. Use `IS NOT DISTINCT FROM` on a partition key to match two null keys. Use `LEFT`, `RIGHT` or `FULL` after `ASOF` to keep unmatched rows on the specified sides. `ASOF SEMI JOIN` and `ASOF ANTI JOIN` select left rows with and without a match, respectively.

The ON condition must contain exactly one ordering comparison and may add `=` or `IS NOT DISTINCT FROM` comparisons between columns of opposite inputs, joined by `AND`. Other conditions fail with a `FormatException` such as `Invalid ASOF condition 'a.t >= b.t OR a.k = b.k': Unsupported predicate at 'OR'; combine comparisons with AND.`

`POSITIONAL JOIN` streams both inputs and fills missing columns with nulls until the longer input ends. Specify the order inside each input when pairing depends on a particular sort order.

```sql
SELECT x, y FROM range(3) a(x) POSITIONAL JOIN range(2) b(y);
```

For async sequences, pass projections for a pair, an unmatched left item and an unmatched right item. An omitted side projection (`null`) in `AsOfJoin` drops those unmatched items. Here the constant partition key places all values in one group and `default` selects the standard comparers.

```csharp
using ReactiveDB;

int[] leftValues = [1, 2];
int[] rightValues = [2];
var left = leftValues.ToAsyncEnumerable();
var right = rightValues.ToAsyncEnumerable();
var token = CancellationToken.None;
var nearest = left.AsOfJoin(
    right, static x => (0, x), static y => (0, y), AsOfMatch.AtOrBefore,
    (static (x, y) => x + y, static x => x, null), default, token);
var pairs = left.PositionalJoin(
    right, (static (x, y) => x + y, static x => x, static y => y), token);
var byTime = await nearest.ToArrayAsync(token); // [1, 4]
var byPosition = await pairs.ToArrayAsync(token); // [3, 2]
```

### Fluent joins and set operations

- Fluent `InnerHashJoin` and `OuterHashJoin` buffer right rows. Each non-null key stores the first row directly and adds a list only if another right row has the same key. Repeated matches for a left row follow right input order. The outer projection tuple specifies the matched projection and optional left-only and right-only projections. Supply both for full outer joins. `SemiJoin` and `AntiJoin` index right keys and preserve left multiplicity. Null keys never match.
- `IntersectAll` and `ExceptAll` preserve multiplicities using row equality. Supply a structural comparer for reference types without value equality.
- Use a nonrecursive `WITH` clause to define local tables in dependency order. For example, `WITH totals(region, revenue) AS (SELECT region, SUM(amount) FROM sales GROUP BY region) SELECT region FROM totals WHERE revenue > 100`. The optional column list must name every output. Names are case-insensitive and local names take precedence over catalog entries.
- By default, each nonrecursive common table expression buffers its rows on first use within an enumeration. `AS MATERIALIZED` makes that behavior explicit. `AS NOT MATERIALIZED` allows streaming for pure definitions. Repeated references to a streamed definition need a reusable input. Concurrent enumerations have separate caches and share the captured catalog view.
- A parenthesized query can supply either side of a `JOIN` or the source of a `SELECT`. For example, `SELECT recent.id FROM (SELECT id FROM sales ORDER BY id DESC LIMIT 10) AS recent ORDER BY recent.id` returns the ten highest identifiers in ascending order. Source nesting is limited to 64 scopes.
- `AS` is optional before a select-list alias: `SELECT price * quantity total, count(*) "row count"`. The alias must follow a complete expression and end the item. Write `AS` when the alias is a SQL keyword such as `order`, `left`, `end`, `filter` or `at`, or an interval unit directly after an interval. Stored views and macros, and `current_query()`, show the alias with `AS`.
- Compound queries support `UNION`, `INTERSECT` and `EXCEPT`, each with optional `ALL`. Without `ALL`, duplicates are removed and nulls compare equal. Ordinary set operators align columns by position using the first projection’s names. Wildcards on catalog tables follow `WithColumn` declaration order. Use `AS` to rename a column. `UNION [ALL] BY NAME` matches names case-insensitively, appends new columns in encounter order and fills absent fields with nulls.
- `INTERSECT` binds more tightly than `UNION` and `EXCEPT`. Parenthesize an operand to give it its own ordering or page. A trailing `ORDER BY`, `LIMIT` or `OFFSET` applies to the combined result. For example, `SELECT id, amount AS total FROM sales UNION ALL BY NAME SELECT id FROM pending ORDER BY id LIMIT 20` gives pending rows a null total.
- Set operators widen known numeric inputs before comparing or returning rows. For example, `SELECT 1 AS n UNION ALL SELECT i FROM range(2) t(i)` returns three `BIGINT` values. Explicit casts and declared columns contribute to the result type even when their input is empty. Numeric `VALUES` columns also use a shared type across their rows.
- Fixed-point results reserve space for the largest whole part and the largest scale up to 28 digits. Values outside that domain raise an overflow error.
- Projected literals contribute their types even when a filter removes every row. For example, `SELECT '1' AS v UNION SELECT 1` returns one text value. Booleans convert to numbers when paired with numeric inputs, and dates convert to midnight when paired with timestamps. Use explicit casts when creating a table from a `VALUES` column that mixes text and numbers.
- Set operations choose the higher type in ascending order of precedence from boolean through numeric, time, date, timestamp, interval, text, blob and UUID. An invalid conversion such as malformed UUID text raises a format error. Use explicit casts for expressions without a declared type and mapped stream columns.
- For lists and arrays with known element types, set operations convert elements before comparing rows. For example, `SELECT [1, NULL] AS v UNION SELECT CAST([1, NULL] AS BIGINT[])` returns a single `BIGINT[]` with its null element intact. Two fixed arrays use the larger declared length at each level. A shorter array raises a format error during conversion. Cast either side to a variable-length list to combine different lengths. Cast mixed constructor elements explicitly when their common type is unknown.
- Set operations align known struct fields by name, ignoring case. They keep the left field order, append new names from the right and fill missing fields with nulls. For example, `SELECT unnest(s) FROM (SELECT struct_pack(a := 1) AS s UNION ALL SELECT struct_pack(b := 2)) t` returns `(1, NULL)` and `(NULL, 2)`. Shared fields use a common type, including inside nested structs and lists. Direct inserts still require the declared fields.
- A mapped stream is enumerated separately for each operand and must be reusable. Catalog queries bind all operands against one captured view. Set-expression nesting is limited to 128 levels.

## Subqueries

An uncorrelated subquery reads from its own sources and can use earlier common table expressions. It cannot refer to a column of the enclosing row. ReactiveDB evaluates these operands before scanning the parent and binds their typed values for that enumeration. Use an alias for a stable result column name.

```sql
WITH scores AS (SELECT i FROM range(5) t(i))
SELECT i, (SELECT MAX(i) FROM scores) AS best
FROM scores
WHERE i > (SELECT AVG(i) FROM scores)
  AND i IN (VALUES (1), (3), (4))
ORDER BY i
```

This returns `(3, 4)` and `(4, 4)`. A scalar subquery must project one column. An empty result yields `NULL` and multiple rows raise `InvalidOperationException`. Use `EXISTS` or `NOT EXISTS` to check whether a query returns any rows, regardless of the values or number of columns.

- `IN` and `= ANY` check for a match. `NOT IN` and `<> ALL` check for its absence. A nonmatching probe against an input containing null yields unknown in both cases.
- `ANY` and `SOME` require one true comparison. `ALL` requires every comparison to be true. For empty input, `ANY` is false and `ALL` is true even when the probe is null.
- Membership uses a hash index. Ordered comparisons retain only the smallest and largest non-null values and whether a null was present. Use comparable values on both sides.

### Correlated subqueries

Use a source alias to make an outer reference explicit. An [unqualified column in a nested query](OuterLevels.md) resolves to the nearest scope that defines it. See examples for [join predicates](JoinOuter.md), [grouped projections and HAVING](GroupOuter.md), and [VALUES in set operations](SetOuter.md). The following query looks up the greatest value below each outer value.

```sql
SELECT a.i, (SELECT MAX(b.j) FROM range(5) b(j) WHERE b.j < a.i) AS peak
FROM range(4) a(i)
ORDER BY i
```

| i | peak |
|---|---|
| 0 | NULL |
| 1 | 0 |
| 2 | 1 |
| 3 | 2 |

Each row supplies its own parameters. A subquery in a grouped `SELECT` or `HAVING` can refer to the current group key. A CTE inside a correlated subquery uses the current outer values. The final `ORDER BY` can evaluate expressions, and `QUALIFY` can use a window call without adding it to the result columns. A local alias hides an outer alias of the same name. Correlated scalar queries support aggregates, [ordering by an enclosing value](OrderedOuter.md), [window expressions](WindowOuter.md), inner ordering and limits. A scalar query returning multiple rows raises `InvalidOperationException`. Use `EXISTS`, `IN`, `ANY`, `SOME` or `ALL` when several rows can match.

A direct equality such as `WHERE b.j = a.i` can use an index built once per enumeration. The index preserves duplicate inner rows and excludes null keys. Integer series check bounds and stride directly. Other predicates can scan the inner input for each outer row. Use a replayable input for those queries.

A nested `SELECT` or `WHERE` can read several enclosing rows at once. In this example the innermost query adds the current order's quantity to a fee from the intermediate row.

```sql
SELECT (SELECT (SELECT a.v + b.n)
        FROM (VALUES (1, 2)) b(k, n)
        WHERE b.k = a.k) AS total
FROM (VALUES (1, 10), (1, 20), (2, 30)) a(k, v)
ORDER BY v;
```

The totals are 12, 22 and `NULL`. The first two rows share a lookup key and each supplies its own quantity. Key 2 has no matching fee. Nested subqueries in an update assignment or a write filter can also reference the target alias. A closer alias hides all columns of the more distant alias, even when a requested column is missing locally.

### Lateral joins

Use a lateral derived table to run a query for each row on the left. An inner `ORDER BY` and `LIMIT` apply independently to each row. This query returns the largest earlier tick for every input, including inputs with no earlier tick.

```sql
SELECT a.i AS tick, b.j AS previous_tick
FROM range(4) a(i)
LEFT JOIN LATERAL (
    SELECT c.j FROM range(3) c(j)
    WHERE c.j < a.i
    ORDER BY c.j DESC LIMIT 1
) b ON TRUE
ORDER BY tick;
```

The previous ticks are `NULL`, 0, 1 and 2. Use `CROSS JOIN LATERAL` to emit every pair, or a regular `JOIN LATERAL` with `ON` or `USING` to filter pairs. A left join keeps unmatched inputs even if the filter rejects every candidate. Semi and anti joins stop at the first qualifying candidate.

The right query can read preceding aliases, including those in a join chain. For scalar expressions and filters, a local name takes precedence over a bare name from the left. Prefer qualified names for clarity. You can omit `LATERAL` for dependent derived tables. The comma form `FROM range(2) a(i), LATERAL (SELECT a.i + 1 AS n) b` is also a cross join.

With C# streams, the right selector receives the left item and the active cancellation token. Supply a second projection to keep unmatched items, or pass `null` to omit them.

```csharp
using ReactiveDB;

int[] leftValues = [1, 2];
var left = leftValues.ToAsyncEnumerable();
var rows = left.LateralJoin(
    static (x, _) => Enumerable.Range(0, x).ToAsyncEnumerable(),
    static (_, y) => y > 0,
    (static (x, y) => x + y, static x => -x),
    CancellationToken.None);
var values = await rows.ToArrayAsync(); // [-1, 3]
```

Dependent right inputs cannot use right, full, positional or as-of joins.

### Subqueries in join conditions

A subquery in `ON` can use qualified columns from either candidate row and from earlier joins. For example, keep each input tick and match the corresponding right tick only when it is present in the allowed series.

```sql
SELECT a.i, b.j
FROM range(3) a(i)
LEFT JOIN range(3) b(j)
  ON EXISTS (
      SELECT 1 FROM range(2) c(k)
      WHERE c.k = a.i AND c.k = b.j
  )
ORDER BY a.i;
```

The result pairs are `(0, 0)`, `(1, 1)` and `(2, NULL)`. The predicate tests actual candidate pairs before the join fills missing columns with nulls. Only true results match. A scalar subquery with no rows produces null, and one with multiple rows raises `InvalidOperationException`.

Use scalar expressions, `EXISTS`, `IN` or quantified comparisons in ordinary and lateral join predicates. A subquery that depends only on the left row runs once when that row has candidates. A reference to the right input requires evaluation for each candidate tested. For a simple equality between two columns, prefer a direct join to use the hash lookup. As-of joins still require their ordering comparison and optional equality keys.

The asynchronous `LateralJoin` overload accepts a predicate returning `ValueTask<bool>`. The third argument to the predicate is the active enumeration token. This example checks a stream of allowed values before returning a pair.

```csharp
using ReactiveDB;

int[] allowedValues = [1, 3];
int[] inputValues = [1, 2];
var allowed = allowedValues.ToAsyncEnumerable();
var source = inputValues.ToAsyncEnumerable();
var matches = source.LateralJoin(
    static (x, _) => Enumerable.Range(0, x + 1).ToAsyncEnumerable(),
    (_, y, token) => allowed.ContainsAsync(y, cancellationToken: token),
    (static (x, y) => (x, y), null),
    CancellationToken.None);
```

## Recursive queries

Use `WITH RECURSIVE` to traverse a hierarchy or graph. The seed produces the first generation. The recursive table name gives each step the preceding generation. Execution stops when there are no more rows to forward.

```sql
WITH RECURSIVE reachable(n) AS (
    SELECT 1
    UNION
    SELECT e.destination
    FROM reachable r
    JOIN (VALUES (1, 2), (2, 3), (3, 1), (2, 4)) e(source, destination)
        ON r.n = e.source
)
SELECT n FROM reachable ORDER BY n
```

The result is 1, 2, 3 and 4. The edge from 3 back to 1 cannot restart the cycle because `UNION` remembers every distinct output row. Adding a changing depth column makes revisits distinct. Use a depth bound in that case.

`UNION ALL` preserves duplicates and skips the visited set. Include a stopping condition or use a streaming outer `LIMIT`. Sorting and aggregation can require all rows before the limit takes effect. Ordinary recursive definitions stream by default. Use `AS MATERIALIZED` to buffer a finite result for reuse.

The two operands must have the same width. Columns match by position. Put the recursive reference in the final operand and place ordering and paging in the outer query.

In a positional insertion, an explicit recursive heading supplies the names for every anchor and step position. Repeated expressions or expression aliases remain separate values, just as in a headed nonrecursive insertion source. For example, `WITH RECURSIVE t(x, y) AS (SELECT 1, 2 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT x, y FROM t` inserts `(1, 2)`, `(2, 2)` and `(3, 3)`. The heading must contain unique names and match the source width. Standalone queries retain their existing duplicate projection name validation.

When the seed or step contains a volatile operation, references share the generated rows within one execution under either materialization directive. An unkeyed scan buffers only the prefix produced so far. A later scan can replay that prefix and request more rows. Enumerating the query again starts a fresh execution.

For [mutually recursive definitions](MutualRecursion.md), each step reads the previous generation of every relation it references. A step can read the accumulated rows of a keyed member with `recurring.name`. All members finish reading before any keyed changes become visible. The cycle stops when all members produce no new working rows. A `WITH RECURSIVE` definition can also depend on a helper declared later in the same clause.

### Keyed recursion

Add `USING KEY` after the recursive table's column list to keep one result per key. List the column names that identify a row, for example `USING KEY (warehouse, product)`. A new candidate with the same key replaces the previous values. When several candidates share a key, the last candidate wins for each column without an aggregate.

To combine values across generations, include an aggregate for each column you want to reduce. For example, this query starts two counters, reduces each counter toward zero, and returns the average of all values it produced.

```sql
WITH RECURSIVE counters(id, value) USING KEY (id, AVG(value)) AS (
    VALUES (1, 4), (2, 6)
    UNION ALL
    SELECT id, value - 1 FROM counters WHERE value > 0
)
TABLE counters ORDER BY id;
```

The averages are 2 and 3. `TABLE counters` is shorthand for `SELECT * FROM counters`. Each aggregate includes the seed and every candidate for that key.

| Recursive operator | Rows passed to the next step |
| --- | --- |
| `UNION` | One finalized row per new or changed key. Processing stops when no result changes. |
| `UNION ALL` | Every candidate in its original form, even if the accumulated value stays the same. |

**Include a stopping condition with keyed `UNION ALL`.** A keyed query produces its final rows after recursion finishes. An outer `LIMIT` cannot stop an infinite keyed recursion. Use `UNION` with a converging reduction such as `MIN(distance)` for a graph with cycles and nonnegative edge costs.

Inside the step, `recurring.t` reads the accumulated results through the previous generation. In the example below, `d` supplies the next raw value and `h` supplies the total before that value is added.

```sql
WITH RECURSIVE t(id, v, previous) USING KEY (id, SUM(v)) AS (
    SELECT 1, 1, 0
    UNION ALL
    SELECT d.id, d.v + 1, h.v
    FROM t d JOIN recurring.t h ON h.id = d.id
    WHERE d.v < 4
)
TABLE t;
```

The final row has `id = 1`, `v = 10` and `previous = 6`. A keyed definition shares its completed result by default. Specify `AS NOT MATERIALIZED` to evaluate independent scans of a pure definition. You can feed the final rows into [a write](#named-queries-in-writes) by replacing `TABLE t` with `INSERT INTO totals SELECT * FROM t` for a compatible destination.

## Lists and UNNEST

Construct read-only lists with brackets, `list_value(...)` or `list_pack(...)`. Indexing starts at one. Negative indices count from the end, so `[10,20][-1]` returns 20. Missing positions return null.

```sql
SELECT id, unnest(samples) AS reading, generate_subscripts(samples, 1) AS position
FROM (VALUES (1, [12,15]), (2, []), (3, [18])) t(id, samples)
ORDER BY id, position
```

The output is `(1,12,1)`, `(1,15,2)` and `(3,18,1)`. A null or empty list contributes no elements. Multiple calls in a projection advance together and pad shorter inputs with nulls. Use `recursive := true` for nested lists or `max_depth := 2` to expand two levels. Use `generate_subscripts(grid, 2)` for column positions in a rectangular grid. The dimension can vary by input row. Inspect its width with `array_length(grid, 2)` and its rank with `array_ndims(grid)`.

Use `SELECT sum(n) FROM unnest([1,2,3]) AS t(n)` to aggregate the expanded rows. Put grouping and window operations in an outer query. See [list relations](ListRelations.md) for lateral joins and `WITH ORDINALITY`.

### Expanding struct fields

In a projection, `unnest` expands a [named struct](StructValues.md) into one column per field in declaration order. A struct alone preserves the row count. Lists inside its fields stay in their cells, including during recursive struct expansion.

```sql
SELECT unnest(struct_pack(number := n, items := [n, NULL]))
FROM (VALUES (1), (2)) t(n);

SELECT item.* FROM (SELECT struct_pack(a := 1, b := 'row') AS item) q;

SELECT unnest(struct_pack(a := 1, details := struct_pack(b := 2)), recursive := true);
```

By default a nested struct remains a single value. Use `max_depth := 2` to expose one additional level, or `recursive := true` to expose all nested fields. The planner obtains field names from `struct_pack` and can expand a direct struct column from a derived table without sampling its rows. Use [conditional struct projections](ComputedStruct.md) to expand `IF`, `CASE` or `COALESCE` results. Use [struct wildcard modifiers](StructExpand.md) to exclude, replace or rename fields in `s.*`. Arbitrary runtime dictionaries have no declared field list.

`flatten(list)` concatenates the inner lists into one list, removing exactly one level while preserving element order. For example, `flatten([[1,2], NULL, [], [NULL,3]])` returns `[1,2,NULL,3]`. A null input returns null. An empty input returns an empty list. Null and empty inner lists contribute no elements, but null elements inside an inner list are preserved. The argument must be a list of lists (or null). Scalar inputs and non-null scalar inner elements are invalid.

`list_resize(list, size[, value])` and its alias `array_resize` retain the original prefix, truncating excess elements or padding with `value` (null by default). For example, `list_resize([1,2], 4, 9)` returns `[1,2,9,9]`. A null list returns null. A null size produces an empty list. Sizes must be non-negative and within the runtime array length limit. Decimal sizes round to the nearest integer, with midpoint values rounded away from zero. Floating-point midpoint values round to even. Large results require proportional memory.

`list_zip(list, ...[, truncate])` combines corresponding positions into tuples. Its alias is `array_zip`. By default, the result has the length of the longest input, with null padding for shorter lists. Pass a final `true` to truncate to the shortest input instead. A null list is treated as empty. An untyped final null is treated as a null list; explicitly cast a null flag to `BOOLEAN` to use the default padding behavior. Tuple positions are one-based and can be accessed using brackets, `struct_extract` or `struct_extract_at`.

```sql
SELECT list_zip([1,2], ['a']);       -- [(1,'a'), (2,NULL)]
SELECT array_zip([1,2], ['a'], true); -- [(1,'a')]
SELECT (list_zip([1,2], ['a']))[1][2]; -- 'a'
```

### Store typed lists

Use a positive number inside the brackets for a fixed-length array. For example, `INTEGER[3]` requires exactly three elements. The last pair of brackets describes the outer collection. `INTEGER[2][]` holds a variable number of pairs, while `INTEGER[][2]` holds two variable-length lists.

```sql
CREATE TABLE paths (id INTEGER PRIMARY KEY, points INTEGER[2][]);
INSERT INTO paths VALUES (1, [[1,2], [3,4]]);
SELECT points[2][1] AS x FROM paths WHERE id = 1;
SELECT CAST(['1','2'] AS INTEGER[2]), [1,2]::INTEGER[2];
```

The first query returns `3`. A null element occupies one position. A null array is allowed unless the column is declared `NOT NULL`. A length mismatch rejects the entire write. `TRY_CAST([1] AS INTEGER[2])` returns null. Parenthesize a cast before indexing its result, as in `([1,2]::INTEGER[2])[1]`.

Append `[]` to a scalar type for each level. You can store up to 32 levels. List columns support defaults, nullability and check constraints. Use scalar columns for primary keys, unique constraints and indexes.

```sql
CREATE TABLE batches (
    id INTEGER PRIMARY KEY,
    tags VARCHAR[] DEFAULT [] NOT NULL,
    samples DECIMAL(8,2)[][]
);
INSERT INTO batches VALUES (1, ['active'], [[1.25, NULL], []]);
SELECT tags[1] AS tag, samples[1][1] AS first_sample FROM batches;
```

This returns `active` and `1.25`. The journal and checkpoints preserve the difference between a null list, an empty list and a list containing null elements. `NOT NULL` applies to the list itself. Invalid elements abort the whole write.

Use `CAST(['1', '2'] AS INTEGER[])` or `['1', '2']::INTEGER[]` to convert each element. A failed element conversion makes `TRY_CAST(['1', 'bad'] AS INTEGER[])` return a null list. `CAST` reports the failing element's one-based path. SQL list results are read-only.

| Operation | SQL functions |
| --- | --- |
| Size, non-null count | `length`, `array_length`, `list_count` |
| Element access | `list_extract`, `list_element`, `array_extract` |
| Select elements | `list_select`, `array_select`, `list_where`, `array_where` |
| Search | `list_contains`, `array_contains`, `list_position` |
| Build a new list | `list_append`, `list_prepend`, `list_concat`, `list_reverse` |

Use [list comprehensions and lambdas](ListLambdas.md) to filter and transform values in one expression. For example, `SELECT [x * 2 FOR x IN [1,2,3] IF x > 1]` returns `[4,6]`.

`list_select(values, indices)` returns elements in index order, preserving repeated indices. Indices are one-based. Zero, negative and out-of-range indices produce null elements. Null elements in the index list are rejected.

`list_where(values, mask)` copies positions whose Boolean mask is true. A shorter mask omits remaining values. True positions beyond the values list produce null elements. Null or non-Boolean mask elements are rejected, including positions beyond the values list. Either function returns null for a null list operand and otherwise returns a read-only list. `array_select` and `array_where` are aliases.

```sql
SELECT list_select([10,20,30], [3,1,1,-1]); -- [30,10,10,NULL]
SELECT list_where([10,20], [true,false,true]); -- [10,NULL]
```

## Column selection

A star selects fields in schema order. Qualify it with a table alias such as `l.*` to select one side of a join. Chain modifiers to remove fields with `EXCLUDE` or `EXCEPT`, update expressions with `REPLACE` and change labels with `RENAME`.

```sql
SELECT * EXCLUDE (id) REPLACE (a + 1 AS a) RENAME (b AS total)
FROM (VALUES (1, 2, 3)) t(id, a, b)
```

This produces `a = 3` and `total = 3`. You can also filter labels with `* LIKE 'a%'`, `* ILIKE 'a%'`, `* GLOB 'a*'` or `* SIMILAR TO 'a.*'`. Add `NOT` before the operator to invert the test.

| Expression | Effect |
| --- | --- |
| `COLUMNS(['b', 'a'])` | Selects two fields in the order given |
| `MIN(COLUMNS(* EXCLUDE id))` | Computes a minimum for each other field |
| `COLUMNS(lambda c, i: i > 1)` | Skips the first field using a one-based index |
| `COLUMNS('^v_(\w+)$') AS 'value_\1'` | Labels `v_x` as `value_x` using capture group 1 |
| `coalesce(UNPACK(COLUMNS(*)))` | Passes all fields to one call and returns the first non-null value |

`*COLUMNS(...)` also expands a function argument list. Repeated selectors in one scalar expression must agree. In `WHERE`, the expanded predicates are combined with `AND`. Selectors can also supply keys to `DISTINCT ON` and source columns to `UNPIVOT`.

String selectors search within names. Use `^` and `$` to anchor them. The bounded matcher supports alternation, numbered capture groups, character classes and greedy repetitions. It rejects lookaround and pattern backreferences. In output aliases, `\0` is the full column name and `\1` is the first capture. Use a verbatim C# string to preserve backslashes.

The matcher accepts up to 512 pattern characters, 64 nested groups and 4,096 characters per label. It allows 100,000 evaluation steps per label. Exceeding a limit or selecting no fields raises `FormatException`.

## Pivoting rows

`PIVOT` and `PIVOT_WIDER` turn category values into column names. Use `ON` to choose the category and `USING` for the aggregate. The default aggregate is `COUNT(*)`. A missing cell produces zero for a count and null for a sum. Without `GROUP BY`, the query keeps source columns unused by the category expressions or measures as row keys.

```sql
WITH wide AS (
    PIVOT (VALUES ('east','a',2), ('east','a',3), ('west','b',4))
        t(region, category, n)
    ON category
    USING SUM(n) AS total, COUNT(*) AS tally
    GROUP BY region
)
SELECT region, a_total, a_tally, b_total, b_tally
FROM wide ORDER BY region;
```

The east row has an `a_total` of 5 and an `a_tally` of 2. The west row has a `b_total` of 4 and a `b_tally` of 1.

- Dynamic axes discover non-null categories during aggregation and order the columns by their text labels. The result schema becomes available after the scan. Use a finite input.
- An explicit list such as `ON category IN ('b' AS blue, 'a' AS amber)` fixes column order and retains categories even when absent from the input. Use `NULL AS missing` to name a null category.
- Multiple axes such as `ON category, period` produce every combination of categories with underscore-separated names. A pivot permits up to 100,000 generated columns. Only occupied cells hold aggregate state during the scan.
- Use `ORDER BY` and `LIMIT` after grouping to page wide rows. A dynamic view checks the discovered fields against the schema stored when the view was created. If categories change, replace the view or use an explicit list for a stable schema.

A join can use a pivoted view on either side. The join sees the view's declared names after category discovery. For example, if `samples` contains the categories `x` and `y`, the following view exposes the key and the two sums as `a`, `b` and `c`.

```sql
CREATE VIEW shaped(a, b, c) AS
    PIVOT samples ON k USING SUM(n) GROUP BY id;
SELECT t.id, v.b, v.c FROM keys t LEFT JOIN shaped v ON t.id = v.a;
```

The same rules apply to subqueries and CTEs, including `UNPIVOT` sources. A join with `USING (a)` requires both sides to expose a column named `a`.

The standard form places the measures before `FOR` and requires an explicit list for each axis.

```sql
FROM (VALUES ('east', 'a', 2), ('west', 'b', 4)) t(region, category, n)
PIVOT (SUM(n) FOR category IN ('a', 'b'));
```

### Typed pivots

The typed operation returns only occupied cells. Each subscription creates fresh accumulators. Use `TryGetValue` on `Cells` when a category may be missing. This example uses `ReactiveDB` and `ReactiveUI.Primitives`.

```csharp
using ReactiveDB;
using ReactiveUI.Primitives;

(string Region, string Month, int Sales)[] input =
    [("east", "jan", 10), ("east", "jan", 20), ("west", "feb", 40)];

var totals = input.ToAsyncEnumerable().Pivot(
    static sale => sale.Region,
    static sale => sale.Month,
    static () => 0,
    static (sum, sale) => sum + sale.Sales,
    CancellationToken.None);

var rows = await totals.ToSignal().CollectArrayAsync();
Console.WriteLine(rows[0].Cells["jan"]); // 30
```

## Unpivoting columns

`UNPIVOT` keeps unselected fields on each output row. Each input row produces one result per selected column or group in declaration order. When no destination is specified, the output columns are `name` and `value`.

To include new months automatically, select all columns except the identifiers. A CTE lets you filter, aggregate, or sort the resulting rows.

```sql
WITH sales AS (
    UNPIVOT (VALUES (7, 120, 135), (8, NULL, 90)) t(store, jan, feb)
    ON COLUMNS(* EXCLUDE (store))
    INTO NAME month VALUE amount
)
SELECT month, SUM(amount) AS total
FROM sales GROUP BY month ORDER BY month;
```

February totals 225 and January totals 120. A single-column expression such as `jan * 100 AS jan_cents` can transform a value and label the result. Use explicit casts when you need a common output type across measurements.

For related measurements, group the source columns into tuples of equal width. The following SQL keeps the incomplete second pair.

```sql
FROM (VALUES (7, 10, 15, NULL, 18)) t(store, jan_low, jan_high, feb_low, feb_high)
UNPIVOT INCLUDE NULLS (
    (low, high) FOR month IN (
        (jan_low, jan_high) AS jan,
        (feb_low, feb_high) AS feb
    )
);
```

Without `INCLUDE NULLS`, a null in any selected position skips that tuple. In the simplified syntax, use `ON (jan_low, jan_high) AS jan, (feb_low, feb_high) AS feb INTO NAME month VALUE low, high`.

For typed rows, `source.Unpivot(keySelector, columns, includeNulls, cancellationToken)` returns an async stream of `(Key, Name, Value)` tuples. The method copies the ordered list of named accessors at binding time and evaluates the key once per input row. Each subscription reads a fresh stream. Use `FirstAsync` or `Take` to stop before later measurements are evaluated.

## Distinct results

`SELECT DISTINCT` removes duplicate output rows after grouping, `HAVING` and window filtering. For example, this query returns the different sizes of the groups, once each.

```sql
SELECT DISTINCT COUNT(*) AS size
FROM (VALUES ('a'), ('a'), ('b'), ('b'), ('c')) t(category)
GROUP BY category
ORDER BY size;
```

The result is 1 and 2. To keep the rest of a row while comparing only some fields, use `DISTINCT ON`. The following query selects the highest score per team, breaking ties by player name.

```sql
SELECT DISTINCT ON (team) team, player
FROM (VALUES ('red', 'Ada', 8), ('red', 'Sam', 9), ('blue', 'Jo', 7)) t(team, player, score)
ORDER BY score DESC, player;
```

The result is Sam followed by Jo. Keys can include expressions and multiple columns. Nulls in the same key position compare equal. Numeric keys use decimal comparison and SQL lists compare by content up to 64 nested levels. With grouped or window results, use projected names or aliases as keys. Without ordering, the first occurrence streams immediately. With ordering, the engine keeps one candidate per key and sorts the winners. Exact ties keep the first input row. Add a unique final sort column if input order can vary. `OFFSET` and `LIMIT` apply to the resulting unique rows.

## Ordering and filtering

- `ORDER BY` accepts column names, aggregate output aliases and one-based projection positions, each with optional `ASC` or `DESC` and `NULLS FIRST` or `NULLS LAST`. Nulls default to last in either direction. Use `ORDER BY ALL DESC` to sort every projected column in sequence. Text compares in binary UTF-8 order for valid Unicode.
- Row ordering preserves input order for ties. For a bounded page with `LIMIT + OFFSET` below 2,147,483,647 the sorter scans all matches and retains at most that many rows plus one candidate's sort keys. Without a limit it buffers all matches. Grouped queries materialize and sort the result groups before paging.
- Combine comparisons with `NOT`, `AND`, `OR` and parentheses. Boolean columns and literals can serve as filters directly. Predicates include `IS [NOT] NULL`, `IS [NOT] TRUE`, `IS [NOT] FALSE`, `IS [NOT] UNKNOWN`, `IS [NOT] DISTINCT FROM`, inclusive `[NOT] BETWEEN` and `[NOT] IN` lists. Both filters keep only true results. For example, `id NOT IN (1, NULL)` never evaluates to true. Each predicate is limited to 256 factors, including parentheses and prefix negations.
- `[NOT] LIKE` matches a whole string. `%` matches any sequence and `_` matches one Unicode code point. `[NOT] ILIKE` uses invariant case folding. Use `name LIKE 'sale!_%' ESCAPE '!'` for a literal underscore after `sale`. An empty escape disables escaping. A null input, pattern or escape yields unknown.
- `HAVING` runs after grouping and before ordering and paging. It can reference grouping columns, selected aggregate aliases and additional aggregate calls. For example, `SELECT region, SUM(amount) AS revenue FROM sales WHERE amount > 0 GROUP BY region HAVING COUNT(*) >= 2 AND revenue > 100 ORDER BY revenue DESC` returns two columns. The count is used only for filtering.
- Use `ScanBy`, `RowNumberBy`, `Lag` and `Lead` on explicitly ordered streams. Lag retains at most the offset for each partition. Lead buffers the finite input. Use a nullable selector or an explicit fallback for missing offsets.
