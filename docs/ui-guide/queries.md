# Queries and results

An editor tab lets you ask a source questions in SQL, change its data and keep both the text and the rows. The examples use the sample database. To open it, select **Try sample data** on the start page or **New** > **Sample data**.

You do not need SQL to look at a table. For everything else, the editor proposes names, explains functions and marks mistakes while you write.

## Start with a query of a table

Right-click a table or view in the explorer, and select **Query rows**. An editor opens with a query that reads every column, and runs it. You can change the query and run it again.

To see the rows without SQL, [open the table](tables.md#look-at-the-rows-of-a-table).

## Open an editor

Press <kbd>Ctrl</kbd>+<kbd>N</kbd>, or right-click a source in the explorer and select **New query**.

The editor belongs to the source that you used last, in the explorer or in a tab. Its tab shows the name of the source. The first text is an example. It is selected, so that typing replaces it.

You can open as many editors as you like. Each one has its own connection, and they can run at the same time.

If you close the application or a source, changed editors return when you open the source again. Editors of databases in memory do not return. To start without earlier editors, turn off **Show unsaved editors again when their source is opened** in **Settings…**. A single tab that you close with <kbd>Ctrl</kbd>+<kbd>W</kbd> asks first when its text is not saved.

## Write a query with help

The editor knows the tables, columns, relations and functions of its source.

1. Open an editor for the sample database and type `SELECT * FROM ord`.
2. A list appears below the text, and **orders** is selected in it. Press <kbd>Enter</kbd> or <kbd>Tab</kbd> to accept it. To choose another entry, press <kbd>Down</kbd> first.
3. Continue with ` o JOIN ` and press <kbd>Ctrl</kbd>+<kbd>Space</kbd>. The list now begins with complete joins, such as `customers ON o.customer_id = customers.id`. They come from the foreign keys of the tables.

| To do this | Press |
| --- | --- |
| Open the list yourself | <kbd>Ctrl</kbd>+<kbd>Space</kbd> |
| Accept a proposal | <kbd>Enter</kbd> or <kbd>Tab</kbd> |
| Close the list | <kbd>Esc</kbd> |
| See the arguments of the function at the cursor | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Space</kbd> |

After a dot, the list contains only what belongs to the name before the dot, for example the columns of `o` after `o.`. Names that need quotes get them.

Rest the pointer on a table, column or function to see its type or description.

![The editor proposes the tables that have a relation with orders, together with the condition of the join](images/editor-completion.png)

### Put names into the text

Drag a table or column from the explorer into the editor. Or place the cursor in the text, right-click the entry in the explorer and select **Names** > **Insert name into the editor**. **Copy name** in the same menu puts the name on the clipboard instead.

### Look up a function

1. Press <kbd>Shift</kbd>+<kbd>F1</kbd>, or select **Tools** > **Function reference…**. The function at the cursor is selected.
2. Enter a part of the name or description.
3. Select **Insert** to put the function into the text, or **Open example** to open its example in a new editor.

The list contains the functions of the source that is selected. Some servers do not give descriptions.

## Run a script

A script is one statement or several. End each statement with a semicolon.

1. Enter the script:

   ```sql
   SELECT status, count(*) AS orders FROM orders GROUP BY status;
   SELECT * FROM sales_by_store ORDER BY revenue DESC;
   ```

2. Press <kbd>F5</kbd> or select **Run**.

The statements run in order. Each one that returns rows has its own result, and you can switch between **Result 1** and **Result 2** above the rows. **Messages** lists every statement with its outcome. It appears when a statement returned no rows or failed.

A colored line beside the line numbers marks the part that ran.

![A script with two queries, and the rows of the second one below the editor](images/query-results.png)

### Run only a part

- To run one statement, place the cursor in it and press <kbd>Ctrl</kbd>+<kbd>Enter</kbd>, or select **Run statement**. A thin line beside the line numbers shows which lines belong to the statement at the cursor.
- To run any other part, select it and press <kbd>F5</kbd> or <kbd>Ctrl</kbd>+<kbd>Enter</kbd>.

### Read the outcome

The line below the results tells you what happened:

| Text | Meaning |
| --- | --- |
| **5 rows in 4 ms** | The query is complete, and every row is shown. |
| **First 1,000 rows in 20 ms. More are available…** | The row limit was reached. See [Show more rows](#show-more-rows). |
| **3 statements in 9 ms, 6 rows changed** | The script is complete and changed data. |
| **Failed after 3 ms** | A statement failed. The results area gives the reason. |
| **Canceled after 2.4 s, 5,000 rows received** | You stopped the query. The rows that arrived stay visible, but they are not the whole result, so **Export…**, **Copy to…** and **Save rows as a table…** run the query again. If the script had already finished when you canceled it, the line shows its outcome instead. |
| **Not confirmed after 2.4 s. The command may have been executed.** | A command was sent to a shared database, but no answer came or you stopped waiting. Check the data before you run it again. |

### Correct a mistake

When a statement fails, the results area explains why, and a wavy line marks the place in the text. Select **Show in editor** to go there.

The statements before the mistake stay in effect, and the ones after it do not run. [Use a transaction](#change-several-things-together) when they belong together. PostgreSQL runs the statements of a script as one unit, so that a mistake undoes all of them.

### Run a script of SQL Server

Most scripts from other SQL Server programs run without changes:

- `GO` on a line of its own ends a batch, and `GO 5` runs the batch five times. The commands of `sqlcmd` that start with a colon, such as `:setvar`, are not known. Statements such as `CREATE VIEW` and `CREATE PROCEDURE` must be the first of their batch. Variables end with their batch.
- A name with `@` is a variable when the batch declares it with `DECLARE`. Otherwise it is a parameter, and the editor asks for its value.
- `EXEC` shows every result that the procedure returns. **Messages** shows the texts of `PRINT` and other messages of the server.
- `USE` moves this editor to another database of the server, and the line below the results says so. The explorer and the proposals stay with the database of the source. To work with the other database everywhere, [open it as a source](opening-sources.md#work-with-an-open-connection).

## Give values to a query

Use parameters when you run the same query with different values.

1. Write a name with a `$` where the value belongs:

   ```sql
   SELECT * FROM products WHERE category = $category AND price < $price;
   ```

2. Press <kbd>F5</kbd>.
3. Enter the values and select **Run**.

The next run proposes the same values again. A value is sent as data and never becomes part of the SQL text, so that quotes and semicolons in it are harmless.

You can also write `:name`, `@name` or `?`. Each `?` is a parameter of its own. SQL Server does not know names with `$`, so write `@name` there.

**Automatic** recognizes numbers, dates and logical values. Choose another type beside the value when it does not fit, for example **Text** for a postal code that starts with zero.

![The window that asks for the values of category and price](images/query-parameters.png)

## Stop a query

Press <kbd>Esc</kbd>, or select **Cancel**. You can keep working in other tabs while a query runs.

A script that you start right after you chose a schema waits until the source uses that schema. You can stop it in the same way before it starts. It then changes nothing.

## Show more rows

A query shows the first 1,000 rows. This keeps the application fast, even for tables with millions of rows.

1. Choose **First 10,000**, **First 100,000** or **All rows** in the list beside **Cancel**.
2. Run the query again.

The choice belongs to this editor. To change it for new editors, open **Settings…** with <kbd>Ctrl</kbd>+<kbd>,</kbd> and set **Rows fetched by a new query**.

Large results move to a temporary file, and the line below the results says how much space they use. The settings **Memory for results (MB)** and **Temporary disk space for results (MB)** limit both. When the space is used up, the rows that fit stay visible.

**Export…** above the editor saves every row of the query to a file, whatever is shown. See [Move data](moving-data.md), which also explains **Import…**.

## Read the results

- Drag the edge of a column header to change the width of the column.
- Turn the wheel to scroll. Hold <kbd>Shift</kbd> to scroll sideways.
- Numbers are on the right side of a cell, and other values on the left. A missing value appears as **null** in gray.
- Double-click a cell, or press <kbd>Enter</kbd>, to see its complete value.
- Press <kbd>Ctrl</kbd>+<kbd>F</kbd> in the rows to find a text, and <kbd>Ctrl</kbd>+<kbd>G</kbd> to go to a row.
- Right-click a column header to hide the column with **Hide column**, to keep it in place while you scroll with **Freeze up to this column**, or to change its width with **Fit to contents**.
- Select several cells to see their number, sum, average, minimum and maximum in the lower right corner.

Drag the line between the editor and the results to make one of them larger. The application remembers the height.

### Sort the rows

Right-click a column header and select **Sort ascending** or **Sort descending**. An arrow in the header shows the order. **Order of the query** goes back. The order stays when you run the same query again.

This sorts only the rows that are shown, up to 1,000,000. An exported file keeps the order of the query. To sort or filter the complete table, add `ORDER BY` or `WHERE` to the query:

```sql
SELECT title, price
FROM products
WHERE category = 'Food'
ORDER BY price DESC;
```

## Copy values

1. Select a cell. Drag, or hold <kbd>Shift</kbd> and select another cell, to mark several.
2. Press <kbd>Ctrl</kbd>+<kbd>C</kbd>. To include the column names, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>.

Paste into a spreadsheet, and every value goes into its own cell. <kbd>Ctrl</kbd>+<kbd>A</kbd> selects every row that is shown. You can copy up to 1,000,000 values at once.

To copy the values in another form, right-click them, select **Copy as** and choose **INSERT statements**, **JSON** or **Markdown table**.

## Change data

Use `INSERT`, `UPDATE` and `DELETE`:

```sql
INSERT INTO products VALUES (41, 'Green tea box', 'Drinks', 6.50, TRUE);
UPDATE products SET price = 5.90 WHERE id = 41;
DELETE FROM products WHERE id = 41;
```

A change is saved as soon as its statement finishes. Run a `SELECT` with the same `WHERE` first to see which rows it will reach.

The editor asks before a statement removes or changes everything in a table: `DELETE` and `UPDATE` without `WHERE`, `TRUNCATE`, `DROP`, and columns removed with `ALTER TABLE`. The question names the table and, when the source knows it quickly, the number of rows. Select **Cancel** to run nothing. To run such statements without a question, turn off **Ask before statements that remove or overwrite many rows** in **Settings…**.

![The question before a statement deletes all 24,000 rows of readings](images/query-confirm.png)

In a ReactiveDB database, the application remembers changes that name their table, so that they can be undone. Other sources cannot undo a finished statement. Use a transaction there.

## Change several things together

Use a transaction when changes belong together, or when you want to check them before they are saved.

1. Run the start and the changes:

   ```sql
   BEGIN;
   UPDATE products SET price = price * 1.05 WHERE category = 'Food';
   ```

   SQL Server needs `BEGIN TRANSACTION;` instead of `BEGIN;`.

2. Look at the result in the same editor, for example with `SELECT title, price FROM products WHERE category = 'Food';`. Select this text and press <kbd>F5</kbd>.
3. Select **Commit** above the results to keep the changes, or **Roll back** to undo them.

The strip with both buttons is visible as long as the transaction is open. If you close the tab before, the application asks, because closing undoes the changes. It also asks when you close a tab whose script still changes data, because closing stops the script.

If a statement fails inside a PostgreSQL transaction, the server accepts nothing but its end. **Commit** is then hidden, and **Roll back** undoes the changes. In a ReactiveDB database, a failure undoes the transaction at once, and the line below the results says so.

MySQL and MariaDB save an open transaction as soon as a table is created, changed or removed. The editor tells you before it runs a `DROP` or `TRUNCATE`.

You can also write `COMMIT;` or `ROLLBACK;` at the end of the script.

## Choose the schema of an editor

A list above the editor shows the schema in which names are searched. It is visible when the source has more than one schema. The databases of a MySQL or MariaDB server count as schemas here.

Choose a schema to write names without their schema. The choice applies only to this editor. It also follows statements such as `USE` or `SET search_path`. If you choose a schema while a script runs, it applies as soon as the script has ended.

SQLite, SQL Server and data files do not have this list.

## Edit the text

The most important keys work as in other code editors. Right-click the text to find the same actions in a menu. Those for whole lines are under **Lines**.

| To do this | Press |
| --- | --- |
| Undo or redo | <kbd>Ctrl</kbd>+<kbd>Z</kbd> or <kbd>Ctrl</kbd>+<kbd>Y</kbd> |
| Comment or uncomment the selected lines | <kbd>Ctrl</kbd>+<kbd>/</kbd> |
| Indent or outdent the selected lines | <kbd>Tab</kbd> or <kbd>Shift</kbd>+<kbd>Tab</kbd> |
| Duplicate the selection or line | <kbd>Ctrl</kbd>+<kbd>D</kbd> |
| Move lines | <kbd>Alt</kbd>+<kbd>Up</kbd> or <kbd>Alt</kbd>+<kbd>Down</kbd> |
| Delete lines | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>K</kbd> |
| Go to a line | <kbd>Ctrl</kbd>+<kbd>G</kbd> |
| Change the text size | <kbd>Ctrl</kbd>+<kbd>Plus</kbd> or <kbd>Ctrl</kbd>+<kbd>Minus</kbd>, or hold <kbd>Ctrl</kbd> and turn the wheel |
| Leave the editor with the keyboard | <kbd>F6</kbd> |

### Find and replace text

1. Press <kbd>Ctrl</kbd>+<kbd>F</kbd> to find text, or <kbd>Ctrl</kbd>+<kbd>H</kbd> to replace it as well.
2. Enter the text. The bar shows how many places there are. Select **Next** (<kbd>F3</kbd>) or **Previous** (<kbd>Shift</kbd>+<kbd>F3</kbd>) to go through them.
3. To replace, enter the new text and select **Replace** or **Replace all**.
4. Press <kbd>Esc</kbd> to close the bar.

**Aa** matches capital letters, **W** finds only whole words, and **.\*** reads the text as a regular expression. In a regular expression, the replacement can contain `$1` for the first group.

One press of <kbd>Ctrl</kbd>+<kbd>Z</kbd> undoes **Replace all** completely.

### Arrange SQL

Press <kbd>Shift</kbd>+<kbd>Alt</kbd>+<kbd>F</kbd>, or select **…** above the editor and then **Format SQL**. The selection or the whole text gets one line for each clause. Only spaces and line breaks change. Press <kbd>Ctrl</kbd>+<kbd>Z</kbd> to undo it.

## Keep a script in a file

- Press <kbd>Ctrl</kbd>+<kbd>S</kbd> to save the text in a `.sql` file. The first time, the application asks for a name. A dot on the tab marks text that is not saved yet.
- Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd> to save it under another name.
- To open a file, select **Open** > **Open SQL file…**, or drop the file on the window. The script opens in an editor for the source that is selected in the explorer.

If another program changed the file in the meantime, the application asks before it replaces those changes.

## Give a query a name

Named queries run with one click. Use them for questions that you ask again and again.

1. Write the query. Parameters make it useful for several cases.
2. Select **…** above the editor and then **Save as a named query…**.
3. Enter a name and, if you like, a folder. Select **Save query**.

Run it again in one of these ways:

- Select its button under **Saved queries** on the start page. **All saved queries…** opens the complete list.
- Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd> and type its name.
- Right-click its source in the explorer. The menu ends with the first ten queries of the source.
- Select **Open** > **Saved queries…**, choose it and select **Run**.

The query opens the database file that it was written for. If the source is a server that is not connected, connect first.

To change a named query, select **Open** in **Saved queries…**, edit the text and press <kbd>Ctrl</kbd>+<kbd>S</kbd>. **Rename…** and **Delete…** are in the same window. Deleting cannot be undone.

![The saved queries with a search for category, and the SQL text and last value of the query](images/saved-queries.png)

## Find an earlier script

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>H</kbd>, or select **Open** > **Query history…**.

The list contains the scripts that you ran, the newest first, with their time, duration and number of rows. Failed scripts are red. Enter a few words to search the text, the source and the error. Select the check box that starts with **Only** to see the scripts of the selected source.

Select a script and then **Open in editor**. It opens in a new tab and does not run.

**Remove** deletes one script and **Clear…** all of the list. Clear **Keep a history** to store nothing. Scripts that contain words such as `PASSWORD` or `SECRET` and change something are never stored.

## Save rows as a table

Use this to keep the rows of a query, also in another database.

1. Run the query.
2. Select **…** above the editor and then **Save rows as a table…**.
3. Choose the database, enter the name of the table and select **Create table**.

All rows are stored, also those that the row limit does not show, and the new table opens. A failure leaves no table. Every open source that can be changed is offered, so that you can bring rows from a server or a data file into a ReactiveDB database.

Inside one database, the new columns have the types of the query. In another database, the values decide the types, and exact numbers keep all their decimals. Keys and indexes are not copied. To remove the table again, select it in the explorer and press <kbd>Delete</kbd>.

## Save a query as a view

A view shows the present rows whenever it is read. Use it for a question that others should see like a table.

1. Write one `SELECT` statement without parameters.
2. Select **…** above the editor and then **Save as a view…**.
3. Enter a name and select **Create view**.

The view opens and appears in the explorer. To remove it, select it in the explorer and press <kbd>Delete</kbd>. Data files and sources that you opened only for reading cannot store views.

## Design a database

You can create and change tables, views and indexes with SQL. The explorer shows the change when the script finishes.

```sql
CREATE TABLE returns (
    id INTEGER PRIMARY KEY,
    order_id INTEGER REFERENCES orders (id),
    returned_on DATE NOT NULL,
    quantity INTEGER CHECK (quantity > 0)
);

CREATE INDEX returns_by_order ON returns (order_id);

ALTER TABLE products ADD COLUMN color VARCHAR;
```

To see the details of a table, run `DESCRIBE products;`. On servers and in SQLite, use the statements of that database.

## Keep a result up to date

1. Run a query in a ReactiveDB database.
2. Turn on **Live** above the editor.

The query runs again after every change to the database, for example from another tab. A chart, map, summary or plan beside the grid keeps its settings, the part that you see and what you have selected in it. After **Use all rows**, all rows are read again each time. After **Run and measure**, the measured numbers of the plan stay until you explain the query again. Turn **Live** off to stop. You can run another script at any time, also while the query runs again. Only scripts that read data run again, with up to 10,000 rows. SQLite, servers and data files do not have this switch.

The rows that you have selected stay selected, also when they move to another place. When your row is gone, or when it is not certain which row it is, nothing is selected.

## Query files

When you open a data file or a folder, the explorer lists its tables. Right-click one and select **Query rows** to see how to address it in SQL:

- CSV, TSV, JSON and Parquet files are read with a function and the file name:

  ```sql
  SELECT * FROM read_csv_auto('products.csv');
  SELECT * FROM read_json_auto('orders.json');
  SELECT * FROM read_parquet('history.parquet');
  ```

  You can join several of these files in one query when you opened their folder.

- Excel sheets and Avro, ORC, Arrow, Delta Lake and Iceberg tables are read by name, such as `SELECT * FROM budget;`. A query uses one of them at a time. To join them, [import them](moving-data.md#import-a-file-into-a-new-table) into a database first.

A `.dbrx` database can read CSV, JSON and Parquet files in its own folder in the same way. To use another folder, or to read files from a database in memory, [choose a working folder](opening-sources.md#let-queries-read-files).

## What each source supports

| | ReactiveDB | SQLite | PostgreSQL | MySQL, MariaDB | SQL Server | Data files |
| --- | --- | --- | --- | --- | --- | --- |
| Proposals and help | yes | yes | yes | yes | yes | yes |
| Parameters | yes | yes | yes | yes | yes | yes |
| Transactions | yes | yes | yes | yes | yes | no |
| Schema list | yes | no | yes | yes | no | no |
| **Live** | yes | no | no | no | no | no |
| Save rows as a table there | yes | yes | yes | yes | yes | no |
| Save as a view | yes | yes | yes | yes | yes | no |

Sources that you open only for reading refuse every change.
