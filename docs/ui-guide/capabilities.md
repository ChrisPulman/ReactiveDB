# What you can do, and where

Use this chapter to find out whether something is possible, and where to do it. The first part lists tasks with their command. The second part lists what you write as SQL. The last part tells what the application does not do, and what to do instead.

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd> to find a command by its name. **Database** is the menu at the top. It belongs to the source that you selected in the explorer, and a right-click on the source opens the same menu. [All commands](commands.md) lists the place of every command.

- [Tasks and their commands](#tasks-and-their-commands)
- [What you write as SQL](#what-you-write-as-sql)
- [What the application does not do](#what-the-application-does-not-do)
- [What only .NET programs use](#what-only-net-programs-use)

## Tasks and their commands

### Open data

| Task | Command | Read more |
| --- | --- | --- |
| Open a ReactiveDB or SQLite database, or a CSV, JSON, Excel, Parquet, Avro, ORC or Arrow file | **Open database or data file…** | [Open a database or data file](opening-sources.md#open-a-database-or-data-file) |
| Open a folder of files, a Delta Lake table or an Iceberg table | **Open folder, Delta Lake or Iceberg table…** | [Open a folder of data files](opening-sources.md#open-a-folder-of-data-files) |
| Open files from a web address or a bucket | **Open from the web…**, **Open from S3 storage…** | [Open a file from the web](opening-sources.md#open-a-file-from-the-web) |
| Use PostgreSQL, MySQL, MariaDB or SQL Server | **Connect to a server…** | [Connect to a server](opening-sources.md#connect-to-a-server) |
| Use a database that somebody shares | **Connect to a shared database…** | [Connect to a shared database](sharing.md#connect-to-a-shared-database) |
| Use tables of several sources in one query | **Combine sources…** | [Combine tables from several sources](opening-sources.md#combine-tables-from-several-sources) |
| Use another ReactiveDB database beside yours | **Attach a database…** | [Use the tables of another database](opening-sources.md#use-the-tables-of-another-reactivedb-database) |
| Read many files as one table | **Query files as one table…** | [Read several files as one table](data-files.md#read-several-files-as-one-table) |
| Look at an older version of a Delta Lake or Iceberg table | **Open at a version…** | [Look at an older version](data-files.md#look-at-an-older-version-of-a-delta-lake-or-iceberg-table) |
| See the row groups, codecs and metadata of a file | **Details** on the page of the file | [See what is inside a file](data-files.md#see-what-is-inside-a-file) |

### Look at rows and change them

| Task | Command | Read more |
| --- | --- | --- |
| Sort, filter and search a table | Double-click the table | [Tables and rows](tables.md) |
| Find a value when you do not know the table | **Find a value anywhere** | [Find a value anywhere](questions-and-guided-tasks.md#find-a-value-anywhere) |
| Follow a row to its customer, or to its orders | **Go to referenced row**, **Rows that refer to this row** | [Follow related rows](tables.md#follow-related-rows) |
| Change, add and delete rows | Double-click a cell, and **Save changes** | [Change values](tables.md#change-values) |
| Take back what you saved | **Undo last saved change**, **Undo history…** | [Take back saved changes](tables.md#take-back-saved-changes) |
| Change many rows, or remove duplicates | **Guided tasks** | [Change many rows safely](questions-and-guided-tasks.md#change-many-rows-safely) |
| See changes that others make | **Refresh rows automatically** | [See changes made elsewhere](tables.md#see-changes-made-elsewhere) |

### Get answers

| Task | Command | Read more |
| --- | --- | --- |
| Join, group and count without SQL | **Ask a question** | [Answer a question](questions-and-guided-tasks.md#answer-a-question-about-your-data) |
| Running totals, moving averages, ranks, pivot tables, subtotals, samples, time slots, hierarchies, nearest values | **Guided tasks** | [Choose a guided task](questions-and-guided-tasks.md#choose-a-guided-task) |
| Search texts by words, with the best matches first | **Search words…**, or **Guided tasks** to choose columns, and all or any of the words | [Search a text for words](design.md#search-a-text-for-words) |
| Leave out frequent words, or find other forms of a word | **Word search index…** | [Search a text for words](design.md#search-a-text-for-words) |
| Find nearby places, points in areas, similar vectors | **Guided tasks** | [Work with places and similar rows](questions-and-guided-tasks.md#work-with-places-and-similar-rows) |
| Write SQL with help | **New query** | [Queries and results](queries.md) |
| Look up a function | **Function reference…** | [Look up a function](queries.md#look-up-a-function) |
| Draw a chart | **Chart** beside the rows of a result | [Draw a chart](charts-and-dashboards.md#draw-a-chart-of-a-result) |
| See the missing, smallest and most frequent values of each column | **Profile** on the page of the table | [Find out what a table contains](charts-and-dashboards.md#find-out-what-a-table-contains) |
| Keep numbers and charts in view | **Dashboard** | [Build a dashboard](charts-and-dashboards.md#build-a-dashboard) |
| Find out why a query is slow | **Explain the query** | [Find out why a query is slow](charts-and-dashboards.md#find-out-why-a-query-is-slow) |

### Move data

| Task | Command | Read more |
| --- | --- | --- |
| Store files or pasted rows in a table | **Import data…** | [Import a file](moving-data.md#import-a-file-into-a-new-table) |
| Save rows as CSV, Excel, JSON, Parquet, ORC, Avro, Arrow, SQL, Markdown or a web page | **Export rows…**, **Export several tables…** | [Export rows](moving-data.md#export-rows) |
| Copy rows or tables to another database | **Copy to…**, **Copy tables to…** | [Copy a table](moving-data.md#copy-a-table-or-result-to-another-source) |
| Find the differences between two tables, and remove them | **Compare data…** | [Compare two tables](moving-data.md#compare-two-tables) |
| Save a database as files, and read them again | **Export database as a folder…**, **Import database folder…** | [Save a database as a folder](moving-data.md#save-a-reactivedb-database-as-a-folder) |
| Upload a file | **Publish a file to the web…** | [Publish a file](moving-data.md#publish-a-file-to-the-web) |

### Design a database

| Task | Command | Read more |
| --- | --- | --- |
| Create and change tables, keys, references, checks and indexes | **New table…**, **Change…** | [Design tables](design.md) |
| Find names fast in small and capital letters, or let a rule apply only to some rows | **New index…** | [Indexes for changed text or for some rows](design.md#indexes-for-changed-text-or-for-some-rows) |
| Create views, functions, sequences, schemas and triggers | **New view…**, **New function…**, **New sequence…**, **New schema…**, **New trigger…** | [What works where](design.md#what-works-where) |
| Make the structure of two databases equal | **Compare structure with…** | [Compare two databases](design.md#compare-two-databases-and-make-them-equal) |
| Draw the tables and their relations | **Show diagram** | [Show a diagram](data-model.md#show-a-diagram-of-all-tables) |
| Write a description, a script or C# code | **Describe tables…**, **Script as SQL…**, **Copy as C#** | [See and describe the data model](data-model.md) |
| See what needs a table, view or column | **What uses this?** | [See what uses a table](data-model.md#see-what-uses-a-table-view-or-column) |
| Invent rows for a test | **Fill with sample data…** | [Fill a table with sample data](data-model.md#fill-a-table-with-sample-data) |

### Look after a database

| Task | Command | Read more |
| --- | --- | --- |
| See size, health and activity | **Overview** | [See the state of a database](administration.md#see-the-state-of-a-database) |
| Back up and restore a ReactiveDB or SQLite file | **Back up…**, **Restore a backup…** | [Back up a database](administration.md#back-up-a-database) |
| Back up a server | **Prepare a backup command…** | [Back up a server](administration.md#back-up-a-server) |
| Go back to the state before a change | **Show earlier versions** | [Go back to an earlier version](administration.md#go-back-to-an-earlier-version) |
| Look for damage | **Check for damage…** | [Check a database for damage](administration.md#check-a-database-for-damage) |
| Compact, check and rebuild tables | **Maintain…** | [Maintain tables](administration.md#maintain-tables) |
| Refresh a materialized view of PostgreSQL | **Refresh materialized view…** | [Refresh a materialized view](administration.md#refresh-a-materialized-view) |
| See sessions, locks and slow statements of a server | **Show activity** | [See what is going on](administration.md#see-what-is-going-on) |
| Create users and give them rights on a server | **Show users and rights** | [Decide who may do what](administration.md#decide-who-may-do-what) |
| Let others use chosen queries and commands | **Share this database…** | [Share databases](sharing.md) |

## What you write as SQL

These have no command of their own. Every example works in an editor of the sample database: select **New** > **Sample data**, press <kbd>Ctrl</kbd>+<kbd>N</kbd>, enter the text, and press <kbd>F5</kbd>.

### Join lists below each other, or take one from another

`UNION` puts the rows of two queries below each other without repetition. `EXCEPT` leaves out the rows of the second query, and `INTERSECT` keeps only the rows that both have.

```sql
SELECT city FROM customers
UNION
SELECT city FROM stores
ORDER BY city;
```

### Take some rows for each row of another table

This lists the last three orders of every customer. When all columns come from one table, the guided task **Best rows of each group** does the same without SQL.

```sql
SELECT c.name, recent.placed
FROM customers c
CROSS JOIN LATERAL (
    SELECT placed FROM orders o WHERE o.customer_id = c.id ORDER BY placed DESC LIMIT 3
) recent;
```

### Keep rows only until the database closes

A temporary table is not stored in the file, and only the tab that creates it can use it. It also works in a transaction, with savepoints, and after `USE` has selected another schema. One limit remains: while an attached database is selected with `USE`, a transaction from `BEGIN` to `COMMIT` cannot use temporary tables, views and macros of the tab. A message says so and nothing is changed. Run the statements without `BEGIN`, or select the main database first.

```sql
CREATE TEMP TABLE large_orders AS
SELECT order_id, sum(quantity * price) AS total
FROM order_lines GROUP BY order_id HAVING sum(quantity * price) > 100;
SELECT count(*) AS orders FROM large_orders;
```

### Use a value in several queries

A variable keeps its value until the database closes. All editors of the database can use it. For a value that changes with every run, use [parameters](queries.md#give-values-to-a-query) instead.

```sql
SET VARIABLE vat = 0.2;
SELECT title, price * (1 + getvariable('vat')) AS gross FROM products;
```

### Run a statement again with other values

`PREPARE` keeps a statement under a name until the database closes. `EXECUTE` runs it with the values for `$1`, `$2`, and so on.

```sql
PREPARE cheaper AS SELECT title, price FROM products WHERE price < $1;
EXECUTE cheaper(4);
```

### Add rows, or change them when they exist

```sql
MERGE INTO products p
USING (VALUES (1, 4.50), (99, 7.00)) n(id, price) ON p.id = n.id
WHEN MATCHED THEN UPDATE SET price = n.price
WHEN NOT MATCHED THEN INSERT (id, title, price) VALUES (n.id, 'New product', n.price);
```

For rows from a file, **Import data…** does the same without SQL. See [Add rows to an existing table](moving-data.md#add-rows-to-an-existing-table).

### Change rows with the values of another table

`RETURNING` shows the changed rows.

```sql
UPDATE order_lines l SET price = p.price
FROM products p
WHERE p.id = l.product_id AND p.category = 'Food'
RETURNING order_id, product_id, price;
```

### Undo only a part of a transaction

This works when you run the whole transaction at once, from `BEGIN` to `COMMIT`, without a query between them.

```sql
BEGIN;
UPDATE products SET price = price * 1.1 WHERE category = 'Food';
SAVEPOINT food;
UPDATE products SET price = price * 1.1;
ROLLBACK TO food;
COMMIT;
```

### Choose columns by a pattern

```sql
SELECT COLUMNS('.*(name|city).*') FROM customers;
SELECT * EXCLUDE (email) FROM customers;
```

### Work with lists and structures

A column can hold a list, a structure or a map. `unnest` makes a row for each element, and `generate_subscripts` numbers these rows.

```sql
CREATE TABLE people (id INTEGER, address STRUCT(city VARCHAR, zip INTEGER), tags VARCHAR[]);
INSERT INTO people VALUES (1, {'city': 'York', 'zip': 12}, ['red', 'blue']);
SELECT id, address['city'] AS city, unnest(tags) AS tag, generate_subscripts(tags, 1) AS place FROM people;
SELECT list_transform([1, 2, 3], x -> x * 2) AS doubled;
```

### Repeat a step until nothing is left

A recursive query uses its own rows again. This one makes a list of days.

```sql
WITH RECURSIVE days(day) AS (
    SELECT DATE '2026-01-01'
    UNION ALL
    SELECT day + 1 FROM days WHERE day < DATE '2026-01-31'
)
SELECT day FROM days;
```

### Draw a long series with few points

`lttb` keeps the points that show the shape of a line. This reduces 3,000 measurements to 100.

```sql
SELECT to_timestamp(p['x']) AS at, p['y'] AS temperature
FROM (SELECT unnest(points) AS p
    FROM (SELECT lttb(epoch(at), temperature, 100) AS points FROM readings WHERE store_id = 1) line) few;
```

### Rate the matches of a word search your own way

This searches only the titles. `conjunctive := false` accepts rows with any of the words. The first statement creates the index, like **Search words…** does.

```sql
PRAGMA create_fts_index('products', 'id', 'title', 'category', overwrite = 1);
SELECT title, score
FROM (
    SELECT title, fts_main_products.match_bm25(id, 'green tea', fields := 'title', conjunctive := false, k := 1.2, b := 0.3) AS score
    FROM products) found
WHERE score IS NOT NULL
ORDER BY score DESC;
```

You can leave out every value with `:=`.

| Value | What it changes |
| --- | --- |
| `fields` | The columns to search, with commas between them. They must be in the index. |
| `conjunctive` | `true` finds rows with all words, `false` rows with any of them. |
| `k` | How much a word counts that occurs several times in a row. The usual value is 1.2. With 0, it counts once. |
| `b` | How much a long text lowers the score, from 0 to 1. The usual value is 0.75. With 0, the length does not matter. |

### Keep the largest values of each group in one row

A number after the value makes `max` and `min` return a list. Square brackets take a part of a list or a text.

```sql
SELECT category, max(price, 3) AS dearest, max(price, 3)[1] AS first, min(title)[1:10] AS title
FROM products GROUP BY category;
```

### Calculate with places and shapes

The guided tasks cover the usual questions about places. The other functions are in the [function reference](queries.md#look-up-a-function) under **Places and shapes**. This one returns the kilometers between each store and Amsterdam.

```sql
SELECT name, st_distance_spheroid(st_point(longitude, latitude), st_point(4.90, 52.37)) / 1000 AS km
FROM stores ORDER BY km;
```

### Read whole text files

This returns a row for each file, with its name and text. First [choose the working folder](opening-sources.md#let-queries-read-files), because a database in memory has none. The other functions that read files are in the function reference under **Files in the working folder**.

```sql
SELECT filename, content FROM read_text('*.txt');
```

### Write and read files in a script

Use this when a script repeats the same work. For a single file, **Export rows…** and **Import data…** are easier. The files are in the working folder, which you choose first as described above.

```sql
COPY (SELECT id, name, city FROM stores) TO 'stores.csv' (HEADER, OVERWRITE);
CREATE TABLE branches (id INTEGER, name VARCHAR, city VARCHAR);
COPY branches FROM 'stores.csv' (HEADER);
```

### Read facts about the database

`information_schema` has views with the tables, columns and keys. The functions whose names start with `reactivedb_` list more. The function reference explains them under **Tables**.

```sql
SELECT table_name, column_name, data_type FROM information_schema.columns ORDER BY table_name, ordinal_position;
SELECT * FROM reactivedb_constraints();
```

### Use what only your server has

An editor sends the text to the server unchanged. Therefore you can use every statement of the server, also those without a window here. For example, these need SQL:

| Source | Statement | Example |
| --- | --- | --- |
| PostgreSQL | A type with fixed values | `CREATE TYPE order_status AS ENUM ('open', 'sent');` |
| PostgreSQL | A table in parts | `CREATE TABLE events (at date, note text) PARTITION BY RANGE (at);` |
| PostgreSQL | Rules for each row | `ALTER TABLE orders ENABLE ROW LEVEL SECURITY; CREATE POLICY own_rows ON orders USING (owner = current_user);` |
| MySQL, MariaDB | A task at a certain time | `CREATE EVENT tidy ON SCHEDULE EVERY 1 DAY DO DELETE FROM log WHERE at < now() - INTERVAL 30 DAY;` |
| SQLite | A table for word search | `CREATE VIRTUAL TABLE notes USING fts5(title, body);` |

## What the application does not do

| What | What you can do instead |
| --- | --- |
| Encrypt a ReactiveDB database or a backup, or protect it with a password | Keep the files on an encrypted drive. Before you send a backup, encrypt the finished file with another program. When you [share a database](sharing.md), the connection is always encrypted. |
| Users and rights inside a ReactiveDB or SQLite file | Whoever can open the file can read and change everything. [Share the database](sharing.md) to let others use only the queries and commands that you choose, or use a server. |
| Back up at certain times | Use the scheduler of your system for a server, with the command from **Prepare a backup command…**. Back up a file by hand. |
| Save only what changed since the last backup | A backup always contains everything. Choose a **Compression** to make it smaller. |
| Repair a damaged file | [Go back to an earlier version, or restore a backup](opening-sources.md#recover-a-damaged-database). |
| Open one ReactiveDB file in two programs at once | [Share it](sharing.md), and use it from the other program through the connection. |
| Triggers, cascading deletes, calculated columns, comments, materialized views and types with fixed values in a ReactiveDB database | For fixed values, add a check such as `state IN ('open', 'done')`. Instead of a materialized view, [store the rows of a query](queries.md#save-rows-as-a-table) again when you need them. The other source types have some of these. |
| Add indexes, functions or sequences to an attached ReactiveDB database | Open that database itself. |
| Add an index to a ReactiveDB table for another calculation, or for a condition such as `price > 10` | See [what an index can have](design.md#indexes-for-changed-text-or-for-some-rows). Store the calculated value in a column of its own, and add an index to that column. |
| Use two attached databases in one transaction, or in an `INSERT` that reads one and fills the other | Run the query, and [copy its rows](moving-data.md#copy-a-table-or-result-to-another-source) with **Copy to…**. |
| Fill a table with an `INSERT` that reads files, such as `read_csv` | [Import](moving-data.md#import-a-file-into-a-new-table) the file, or use `COPY`. |
| Change the rows of combined sources, files or views | Change them in their own source, or [import](moving-data.md#import-a-file-into-a-new-table) the file. |
| Write Delta Lake or Iceberg tables | Export Parquet files, and let another program add them. |
| Read or write Shapefile and GeoPackage files | Convert them to JSON, CSV or Parquet with another program. `st_geomfromgeojson`, `st_geomfromtext` and `st_geomfromwkb` read the shapes. |
| Read encrypted Parquet or ORC files, and workbooks with a password | Save them without encryption first. |
| Keep two databases equal all the time | Run **Compare data…** when you need it, or use the replication of your server. |
| Limit the memory or the processors of a query | Stop a query with <kbd>Esc</kbd>. [Settings](administration.md#change-settings) limit the rows that a query collects. **Show database settings** has limits for recursive queries. |

## What only .NET programs use

ReactiveDB is also a library. Some of its parts make sense only in the code of a program: tables with C# types, functions written in C#, queries that send every change to a program, and loading data in many small parts. **Copy as C#** writes the code to begin with. See [Copy a table or query as C# code](data-model.md#copy-a-table-or-query-as-c-code).
