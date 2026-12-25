# Queries and results

Query tabs are where you read and change data. This chapter uses the `products` table from [Get started](getting-started.md#create-a-table-with-some-rows).

## Look at a table

Double-click the table in the explorer. You can also right-click it and select **Query rows**.

A tab opens with a query that reads every column, and runs it. Change the query and press <kbd>F5</kbd> to see something else.

## Open an editor

- Press <kbd>Ctrl</kbd>+<kbd>N</kbd>, or select **New query**. The editor belongs to the source that is selected in the explorer.
- Or right-click a source and select **New query**.

In a ReactiveDB database, the new editor contains `SHOW ALL TABLES;`, which lists the tables. Click in the editor and replace the text with your own.

The tab shows the name of its source. Select the cross on a tab, or press <kbd>Ctrl</kbd>+<kbd>W</kbd>, to close it. The text of a closed tab is not kept, so copy a script that you need again into a file.

## Run a script

1. Enter one or more statements. End each one with a semicolon.
2. Press <kbd>F5</kbd> or <kbd>Ctrl</kbd>+<kbd>Enter</kbd>, or select **Run**.

To run only a part of the script, select that part first.

When a script has several statements, they run in order. The results area shows the rows of the last statement. If a statement fails, the ones before it stay in effect, and the ones after it do not run. Right-click the source and select **Refresh** to see the tables that were created. [Use a transaction](#change-several-things-together) when they belong together.

On a server or in SQLite, the whole script is sent at once.

The line below the results tells you what happened:

| Text | Meaning |
| --- | --- |
| **6 rows in 4 ms** | The query is complete, and every row is shown. |
| **First 1,000 rows in 20 ms. More are available…** | The row limit was reached. See [Show more rows](#show-more-rows). |
| **6 rows changed in 9 ms** | The script changed data. |
| **Failed after 3 ms** | The reason is in the results area. |
| **Canceled after 2.4 s, 5,000 rows received** | You stopped the query. The rows that arrived stay visible. |

## Stop a query

Press <kbd>Esc</kbd>, or select **Cancel** beside **Run**. You can keep working in other tabs while a query runs.

## Show more rows

A query shows the first 1,000 rows. This keeps the application fast and small, even for tables with millions of rows.

Choose **First 10,000**, **First 100,000** or **All rows** in the list beside **Cancel**, and run the query again. The choice is remembered. **All rows** keeps every row in memory, so add a `WHERE` condition for very large tables, or [export the result](moving-data.md#export-a-result). An export always contains every row.

## Read the results

- Drag the edge of a column header to change the width of the column.
- Turn the wheel to scroll. Hold <kbd>Shift</kbd> to scroll sideways.
- Numbers are on the right side of a cell, and other values on the left. A missing value appears as **null** in gray.
- Double-click a cell, or press <kbd>Enter</kbd>, to see its complete value. Use this for long text, binary values and lists. Select **Close** to go back.

![A complete value in its own window](images/value.png)

To sort or filter, add `ORDER BY` or `WHERE` to the query:

```sql
SELECT name, price
FROM products
WHERE category = 'Office'
ORDER BY price DESC;
```

## Copy values

1. Select a cell. Drag, or hold <kbd>Shift</kbd> and select another cell, to mark several.
2. Press <kbd>Ctrl</kbd>+<kbd>C</kbd>. To include the column names, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>.

Paste into a spreadsheet, and every value goes into its own cell. <kbd>Ctrl</kbd>+<kbd>A</kbd> selects every row that is shown. You can copy up to 1,000,000 values at once.

## Change data

Use `INSERT`, `UPDATE` and `DELETE`:

```sql
INSERT INTO products VALUES (7, 'Tent', 'Outdoor', 119.00, 15);
UPDATE products SET price = 34.90 WHERE id = 2;
DELETE FROM products WHERE stock = 0;
```

A change is saved as soon as its statement finishes, and it cannot be undone. Run a `SELECT` with the same `WHERE` first to see which rows a change will reach.

Add `RETURNING` to see the rows that changed:

```sql
UPDATE products SET stock = stock - 1 WHERE id = 1 RETURNING id, name, stock;
```

## Change several things together

Put the statements between `BEGIN` and `COMMIT`. Either all of them take effect or none of them:

```sql
BEGIN;
UPDATE products SET stock = stock - 5 WHERE id = 5;
UPDATE products SET stock = stock + 5 WHERE id = 6;
COMMIT;
```

Select nothing, and run the complete script at once. A transaction cannot stay open between two runs.

## Design a database

Create and change tables, views and indexes with SQL. The explorer shows the change when the script finishes.

```sql
CREATE TABLE sales (
    id INTEGER PRIMARY KEY,
    product_id INTEGER REFERENCES products (id),
    sold_on DATE NOT NULL,
    quantity INTEGER CHECK (quantity > 0)
);

CREATE INDEX sales_by_product ON sales (product_id);

ALTER TABLE products ADD COLUMN color VARCHAR;

CREATE VIEW low_stock AS
SELECT name, stock FROM products WHERE stock < 20;
```

To see the details of a table, run `DESCRIBE products;`. To remove something, use `DROP VIEW low_stock;` or `DROP TABLE sales;`. This cannot be undone.

The [SQL examples](../../README.md#more-sql-examples) show what else ReactiveDB SQL can do. On servers and in SQLite, use the statements of that database.

## Keep a result up to date

1. Run a query in a ReactiveDB database.
2. Turn on **Live** above the editor.

The query runs again after every change to the database, for example from another tab. Turn **Live** off to stop. Only scripts that read data run again. SQLite, servers and data files do not have this switch.

![A query with Live turned on](images/live.png)

## Query files

When you open a data file or a folder, the explorer lists its tables. Double-click one to see how to address it in SQL:

- CSV, TSV, JSON and Parquet files are read with a function and the file name:

  ```sql
  SELECT * FROM read_csv_auto('products.csv');
  SELECT * FROM read_json_auto('orders.json');
  SELECT * FROM read_parquet('history.parquet');
  ```

  You can join several of these files in one query when you opened their folder.

- Excel sheets and Avro, ORC, Arrow, Delta Lake and Iceberg tables are read by name, such as `SELECT * FROM budget;`. A query uses one of them at a time. To join them, [import them](moving-data.md#import-a-data-file) into a database first.

A `.dbrx` database can read CSV, JSON and Parquet files in its own folder in the same way. This example joins a file with a table:

```sql
SELECT p.name, f.quantity
FROM products AS p
JOIN read_csv_auto('deliveries.csv') AS f ON f.product_id = p.id;
```

Files outside that folder cannot be read. An in-memory database cannot read files with SQL.
