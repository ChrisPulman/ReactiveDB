# Design tables and other objects

Create and change tables, views, indexes, functions, and other parts of a database without writing SQL. Every change is shown to you as numbered steps first, and nothing happens until you run them.

The examples use the sample database. To open it, select **Try sample data** on the start page. It exists only in memory, so you can try everything here safely.

All commands of this chapter are in the menu that opens when you right-click an entry in the explorer. Some of them are in its submenus **New** and **Design**. You can also select the entry, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and type a part of the command's name.

## Create a table

Use this to store a new kind of record, such as your suppliers.

1. Select **sample shop 1** in the explorer.
2. Select **New** > **New table…**, or press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>T</kbd>.
3. Enter `suppliers` in **Table name**, and press <kbd>Enter</kbd>.
4. The first column, **id**, is ready. It identifies each row and numbers new rows by itself. Enter `name` for the second column, and press <kbd>Enter</kbd>.
5. Enter `city` for the third column.
6. Select **Create table…**, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>.
7. Read the steps, and select **Create table**, or press <kbd>Enter</kbd>.

The page of **suppliers** opens. The table has no rows yet. The bar at the bottom says **Created suppliers.** To undo this, [delete the table](#delete-a-table-or-another-object).

Each column has these settings:

| Setting | What it does |
| --- | --- |
| **Key** (the key symbol) | The column belongs to the primary key, which identifies each row. |
| **Name** | The name of the column. In a ReactiveDB database, it has only letters, digits, and underscores. A column without a name is left out. |
| **Type** | What kind of values it has. The application suggests a type from the name. You can also type one, such as `VARCHAR(50)`. |
| **Required** | Every row needs a value. |
| **Default** | The value of a new row when you enter none. Put text in single quotes, such as `'open'`. |
| **Unique** | Two rows cannot have the same value. |

When a source has several schemas, choose one in **Schema** beside the name.

![The page of the new table suppliers with the columns id, name, and city](images/new-table.png)

## Create a table from an existing one

Use this for a second table with the same columns, or for a copy.

1. Right-click **orders**, and select **Design** > **New table like this…**.
2. Enter `orders_2024` in **Table name**.
3. To copy the rows as well, select **Also copy 4,000 rows from orders**.
4. Change the columns if you like.
5. Select **Create table…**, and then **Create table**.

The new table has the same columns, keys, references, checks, and indexes.

## Create a table from a query

Use this to keep the result of a query as a table.

1. Right-click **main** in the explorer, and select **New table from a query…**.
2. Enter `order_totals` in **Name**.
3. Enter `SELECT order_id, sum(quantity * price) AS total FROM order_lines GROUP BY order_id` in **Query**.
4. To get only the columns and no rows, clear **Copy the rows too**.
5. Select **Create table**.

The new table opens. It has no keys or checks. [Add them](#add-keys-references-checks-and-indexes) in its structure.

When you already see the rows of a query, you can also [save them as a table](queries.md#save-rows-as-a-table).

## Change a table

1. Right-click **suppliers**, and select **Change structure**. A page of a table that is already open has the section **Structure** at the top.
2. Change the names, types, and other settings of the columns. Select **Add column** for another one. For this example, change the name `city` to `town`.
3. Select **Review changes…**, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>.
4. Read the steps. [Review the steps](#review-the-steps) explains the marks and warnings.
5. Select **Run these changes**, or press <kbd>Enter</kbd>.

The bar at the bottom says **Changed suppliers.**

Before you run the changes, nothing is stored. Press <kbd>Ctrl</kbd>+<kbd>Z</kbd> to take back the last change and <kbd>Ctrl</kbd>+<kbd>Y</kbd> to repeat it. **Discard** goes back to the stored table. After you ran them, change the structure back in the same way. Values that a step deleted cannot be restored.

More commands are in the **…** menu of each column:

| Command | Key | What it does |
| --- | --- | --- |
| **All settings…** | | Shows every setting in a window, also the ones below. |
| **Insert column above** | | Adds a column before this one. |
| **Move up**, **Move down** | <kbd>Alt</kbd>+<kbd>Up</kbd>, <kbd>Alt</kbd>+<kbd>Down</kbd> | Changes the order. |
| **Remove column** | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Delete</kbd> | Removes the column with all of its values. |

**All settings…** also has these:

- **New rows get the next number** numbers new rows by itself. The column needs a whole number type.
- **Formula** calculates the value from other columns, such as `price * quantity`. ReactiveDB databases do not have it.
- **Description** stores a note about the column. PostgreSQL, MySQL, MariaDB, and SQL Server have it.

In the list of columns, press <kbd>Enter</kbd> to go to the next column. After the last one, a new column starts. Press <kbd>Up</kbd> or <kbd>Down</kbd> to go to another column.

If somebody else changes the same table in the meantime, your changes stay on the page, and the window with the steps tells you about it. Press <kbd>F5</kbd> to read a structure again while you have no changes of your own. When that is not possible, the structure stays as it is, and the message at the bottom gives the reason.

![The structure of the table orders with its columns, key, and references](images/table-structure.png)

## Add keys, references, checks, and indexes

These parts are below the columns of a table. Select a number at the top, such as **References 2**, to go to one of them.

| Part | Use it to |
| --- | --- |
| **Keys** | Name the columns that identify a row, or forbid two rows with the same values. |
| **References** | Accept only values that exist in another table, such as the customer of an order. |
| **Checks** | Accept only rows that meet a condition, such as `price > 0`. |
| **Indexes** | Find and sort rows faster. Adding and changing rows takes slightly longer. |
| **Triggers** | Run statements whenever rows change. ReactiveDB databases do not have them. |

This example connects each supplier with a store:

1. Right-click **suppliers**, and select **Change structure**.
2. Select **Add column**. Enter `store_id`, and choose the type `INTEGER`.
3. Select **Add reference**.
4. Select **store_id** below **Columns of this table**.
5. Choose **stores** in **Other table**. Its column **id** is selected already.
6. Select **Add reference**. The list shows **store_id → stores (id)**.
7. Select **Add check**, enter `length(name) > 0`, and select **Add check**.
8. Select **Add index**, select **name**, and select **Add index**.
9. Press <kbd>Ctrl</kbd>+<kbd>S</kbd>, read the steps, and select **Run these changes**.

To change a part, select it. To remove it, select **✕** beside it. In both cases, review and run the changes as before.

The button **Add** at the top has the same commands. In windows with a list of columns, press <kbd>Space</kbd> to select a column, and <kbd>Alt</kbd>+<kbd>Up</kbd> or <kbd>Alt</kbd>+<kbd>Down</kbd> to move it.

**Used by** at the end lists the tables that refer to this one.

Some sources ask for more:

- A reference also has **When the other row is deleted** and **When the values there change**. Choose whether to refuse that, to change or delete the rows here too, or to clear the values. ReactiveDB databases always refuse it.
- An index can have **Columns and expressions**, such as `lower(name), created_at DESC`, **Only rows where** with a condition, and a **Kind**, such as **Words in long texts (full text)**. ReactiveDB databases accept fewer of them. See the next section.

To add only an index or a trigger, right-click the table, and select **Design** > **New index…** or **New trigger…**. These run as soon as you confirm the steps.

### Indexes for changed text or for some rows

An index usually contains the values of columns. In a ReactiveDB database, it can also contain a changed text, or only some of the rows.

| Field | What a ReactiveDB database accepts | Example |
| --- | --- | --- |
| **Columns and expressions** | Columns, and `lower`, `upper`, `trim`, `ltrim` or `rtrim` of a text column, with commas between them. A direction such as `DESC` is not possible. | `lower(email), city` |
| **Only rows where** | One column that `IS NULL`, that `IS NOT NULL`, or that equals a whole number. A number needs a column of the type `INTEGER` or `BIGINT`. | `closed IS NULL` |

![The window that adds an index with lower(email) and city for the customers who have a date in joined](images/index-of-changed-text.png)

Two cases where this helps:

- **People write names in different ways.** With an index on `lower(email)`, a query with the condition `lower(email) = 'ann@example.org'` finds the row without reading the whole table. Select **Each combination of values can occur only once** to forbid the same address in other letters.
- **A rule applies only to some rows.** An index on `customer_id` with **Each combination of values can occur only once** and the condition `closed IS NULL` allows only one open order for each customer, and any number of closed ones.

These indexes stay when you change the structure of a table, rename it, or [save the database as a folder](moving-data.md#save-a-reactivedb-database-as-a-folder). **Compare structure with…** compares them too.

When you copy a table to SQLite or PostgreSQL, its indexes go with it. MySQL, MariaDB and SQL Server get only those that they can have, and a message names the others. SQLite changes only the letters A to Z in `lower` and `upper`. All other sources also change letters such as Ä.

## Review the steps

Every change opens a window with its steps in the order in which they run, each with its SQL. Press <kbd>Enter</kbd>, or <kbd>Ctrl</kbd>+<kbd>Enter</kbd>, to run them. When something can be lost, the keyboard starts on **Cancel** or on the name to type instead. Look for these before you go on:

| You see | It means |
| --- | --- |
| **Goes through every row** | The step can take long in a large table, and others may have to wait. |
| **Deletes data** | Values or rows are lost for good. |
| Red text at the top | Something uses the changed part, some rows have no value in a column that becomes required, or a word search index is deleted. |
| A field **Type … to confirm that its data is deleted** | Type the name exactly. The button works only then. |

**Copy SQL** copies the script. **Open in editor** closes the window and shows the script in an editor, where you can change it and run it yourself.

While the steps run, select **Cancel** to stop them. If a step fails, the window shows the reason:

- **Nothing was changed.** ReactiveDB, PostgreSQL, SQLite, and SQL Server take back all steps.
- **Steps that already ran stay in place…** MySQL and MariaDB cannot take steps back. Close the window. The page shows the table as it is now, so that you can review the remaining changes.

## See the SQL of an object

1. Right-click **orders**, and select **Change structure**.
2. Select **Definition** at the top.
3. Select **Copy** to copy the SQL, or **Open in editor** to continue with it.

Indexes, triggers, sequences, and functions have their own page with their details and their SQL. Double-click them in the explorer, or right-click them and select **Show details**. The buttons **Change…**, **Rename…**, and **Delete…** are at the top of the page. An index and a trigger also have **Open table**.

A column, key, reference, or check opens the structure of its table. In its menu, this is **Show in structure**.

The definition of a table does not include the sequence that numbers its rows.

## Create a view

A view is a stored query that you can use like a table. It always shows the current rows.

1. Select **sample shop 1**.
2. Select **New** > **New view…**.
3. Enter `cheap_products` in **Name**.
4. Enter `SELECT title, price FROM products WHERE price < 5` in **Query**. If a table is selected, the field already has a query of its rows. Replace it.
5. Select **Create view**.

The page of the view opens.

When you already see the rows of a query, you can also [save the query as a view](queries.md#save-a-query-as-a-view).

SQL Server does not store the order of a view, so `ORDER BY` at the end of the query is left out unless it selects the rows, as with `TOP`. Sort the rows when you read the view.

PostgreSQL also has **Store the rows, and refresh them on request**. Such a view answers quickly, but shows the rows of its latest refresh. See [Refresh a materialized view](administration.md#refresh-a-materialized-view).

To change the query later, right-click the view and select **Change…**, or select **Change query…** in the section **Definition**.

## Search a text for words

ReactiveDB databases can find the rows that match words best, much like a search engine.

1. Right-click **products**, and select **Search words…**.
2. The first time, the window **Word search of products** opens. All text columns are selected. Clear the ones that you do not want to search, and select **Create index**.
3. Enter `green tea` in **Words**, and press <kbd>Enter</kbd>.

A page opens with the rows that have both words, best matches first. The column **score** shows how well a row matches. You can also write the search in these ways:

| Enter | To find |
| --- | --- |
| `green tea` | Rows with both words, in any order |
| `green OR tea` | Rows with at least one of them |
| `"green tea"` | Rows with these words side by side |
| `green NOT tea` | Rows with the first word, but not the second |

Write **OR** and **NOT** in capital letters.

The table needs a primary key with one column and at least one text column. These options change what counts as a match:

- **Find other forms of English words:** A search for `run` also finds `runs` and `running`.
- **Ignore these words:** Frequent words that say little about a row, such as `the a and of`.
- **Ignore the words of a table:** Takes these words from a table. You see this choice when the database has a table with only one column, and this column holds text. Each row must have one word. The name of the table can only have the letters A to Z, digits and underscores. When you change the words later, change the index again.
- **Capital letters matter** and **Accents matter:** Make the search stricter.

The index follows every change of the rows.

The guided task [Search texts](questions-and-guided-tasks.md#work-with-texts-and-documents) lets you choose the columns for each search, and shows the words in the found text. To change how matches are rated, [write the search as SQL](capabilities.md#rate-the-matches-of-a-word-search-your-own-way).

To change the columns, right-click the table, and select **Design** > **Word search index…**. Choose all columns and options again, because the database does not tell the present ones. To remove the index, select **Delete the index** there, and then **Change index**.

Some changes to the structure of a table delete its index. The window with the steps tells you so. Create the index again afterwards.

## Create a function and run it

A function gives a calculation or a query a name, so that you can use it in every query of the database.

1. Select **New** > **New function…**.
2. Enter `with_tax` in **Name**.
3. Enter `price, rate := 0.2` in **Parameters**. The value after `:=` is used when you leave the parameter out.
4. Leave **Result** at **One value**. Choose **Rows and columns** for a query.
5. Enter `price * (1 + rate)` in **Expression or query**.
6. Select **Create function**. The page of the function opens.
7. Select **Run…**.
8. Enter `100` in **price**, and press <kbd>Enter</kbd>.

The result **120.0** appears below the definition. To open the page again, double-click **with_tax** below **Functions** in the explorer.

On PostgreSQL, MySQL, MariaDB, and SQL Server, choose the **Kind**: a function, a procedure, or on PostgreSQL a function for a trigger. **Statement** starts with an example that you change. To correct it later, select **Change…** on its page. The name in the statement must stay the same.

When you run a procedure of SQL Server, its page shows every result that it returns, and the values of its `OUTPUT` parameters.

ReactiveDB does not list the default values of parameters. When you select **Change…**, add them again.

## Create a sequence

A sequence hands out numbers. A numbered column of a new table gets one by itself, so you need this only for special cases, such as invoice numbers that start at 1,000.

1. Select **New** > **New sequence…**.
2. Enter `invoice_numbers` in **Name** and `1000` in **First value**.
3. Select **Create sequence**. A page shows the sequence with its next value.

To use it, enter `nextval('invoice_numbers')` as the default of a column, or `NEXT VALUE FOR dbo.invoice_numbers` on SQL Server. **Difference between values**, **Smallest value**, **Largest value**, and **Start again after the last value** are optional.

Select **Change…** on its page to set another next value. A smaller next value can hand out numbers that are already in use.

## Create a schema

A schema keeps tables that belong together apart from others. In MySQL and MariaDB, it is called a database.

1. Select **New** > **New schema…**. For MySQL and MariaDB, select **New database…**.
2. Enter a **Name**, and select **Create schema** or **Create database**.

New tables, views, and functions then offer the schema in their windows.

## Rename a table or another object

1. Select **orders** in the explorer, and press <kbd>F2</kbd>. You can also right-click it and select **Rename…**.
2. Enter the new name. The window shows what uses the table, here two views. On ReactiveDB, these keep the old name and stop working until you change them.
3. Select **Rename**, or press <kbd>Enter</kbd>.

All rows stay as they are. To undo this, rename it back. Columns, keys, indexes, views, sequences, and functions work in the same way. A schema can be renamed only in PostgreSQL.

## Delete all rows of a table

This empties a table and keeps its structure.

1. Right-click **order_lines**, and select **Delete all rows…**.
2. Read how many rows are deleted, and which tables refer to them.
3. If the window asks for the name of the table, type it.
4. Select **Delete all rows**.

In a ReactiveDB table with a primary key, you can take this back for 30 minutes. See [Take back saved changes](tables.md#take-back-saved-changes). In all other tables, the rows are lost for good.

If rows of another table still refer to these, the database can refuse the change. Delete those rows first.

## Delete a table or another object

1. Select **customers** in the explorer, and press <kbd>Delete</kbd>. You can also right-click it and select **Delete table…**.
2. The window shows how many rows are lost, and what uses the table. Here, **orders** refers to it.
3. To delete these connections too, select **Also delete the views, references and default values that use it**. Otherwise, the database can refuse the change.
4. Type `customers` to confirm.
5. Select **Delete table**.

This cannot be undone. [Back up the database](administration.md#back-up-a-database) first if you are not sure. Views, indexes, functions, sequences, triggers, and schemas work in the same way. A schema is deleted with everything in it. The schema **dbo** of SQL Server always stays. The window asks for the name only when data is lost.

![The window that asks for the name of the table customers before it is deleted](images/delete-table.png)

## Compare two databases and make them equal

Use this to find what differs between a test database and the real one, and to write a script that makes the change. Tables and views are compared, but not their rows, functions, or sequences.

1. Open both databases. For this example, select **New** > **Sample data** for a second sample database.
2. Right-click **sample shop 1**, and select **Compare structure with…**.
3. Choose **sample shop 2** in **Compare with**, and select **Compare**.

The page shows what has to change in the second one to match the first. If you followed the examples above, **suppliers** has the mark **Missing**.

| Mark | It means |
| --- | --- |
| **Missing** | Only the first one has it. It is created. |
| **2 differences** | Both have it, but it differs. The lines below name the differences. |
| **Only here** | Only the second one has it. It is deleted with its rows when you choose it. It is not chosen by itself. |
| **Same** | Nothing differs. You see these when you select **Show what is the same**. |

4. Choose the changes that you want. **Choose all** also chooses entries that are deleted. **Choose none** starts over. Press <kbd>Space</kbd> to choose the selected entry.
5. Select **Review changes…**, read the steps, and select **Run all steps**. The page then says **Both structures are the same.**

Instead of running the steps, select **Save script…** for a file with the SQL, or **Open in editor**.

**Swap** changes the first one instead of the second one. **Compare again**, or <kbd>F5</kbd>, reads both again.

You can also compare one schema or one table. Right-click it, and select **Compare structure with…**. For a table, it is in **Design**. For MySQL and MariaDB, choose the database in **What to compare**. Two kinds of databases can be compared too. The types are then translated. Data files can be compared, but not changed.

![The comparison of two sample shops with two changed tables, one missing table, and one table that only the second one has](images/compare-structure.png)

## What works where

| Source | Tables, views, indexes | Triggers | Functions | Sequences | Schemas | Word search |
| --- | --- | --- | --- | --- | --- | --- |
| ReactiveDB | Yes | No | Yes | Yes | Yes | Yes |
| SQLite | Yes | Yes | No | No | No | No |
| PostgreSQL | Yes | Yes | Yes | Yes | Yes | No |
| MySQL | Yes | Yes | Yes | No | Yes | No |
| MariaDB | Yes | Yes | Yes | Yes | Yes | No |
| SQL Server | Yes | Yes | Yes | Yes | Yes | No |
| Data files and folders | Look and compare only | No | No | No | No | No |
| Database links | No | No | No | No | No | No |

A table that cannot be changed shows the reason above its columns. This happens when:

- The database was opened for reading only. [Open it](opening-sources.md#open-a-database-or-data-file) without that option.
- It is a data file. [Import the rows](moving-data.md#import-a-file-into-a-new-table) into a database to change its structure.
- It is a view. Its columns come from its query. Change the query in the section **Definition**.
- A .NET application created the table. Change it in that application.

Other limits:

- PostgreSQL and SQL Server cannot change the order of existing columns.
- SQL Server cannot start or stop numbering the rows of an existing column. Add a new column for the numbers instead.
- SQLite refuses to rename a column when a view uses it through another view. Nothing changes in that case.
- Tables of an attached ReactiveDB database cannot get indexes, sequences, or functions here. Open that database itself to add them.
