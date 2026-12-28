| **Filters that find single values faster** | Parquet only. Adds Bloom filters, with which many programs skip the parts of the file that do not contain a value. They help most when you look up numbers or codes that are not sorted. The file becomes larger. [Ask whether a file contains a value](data-files.md#ask-whether-a-parquet-file-contains-a-value) uses them too. |
| **Checksums that reveal damage** | Parquet only. Programs that read the file can notice when a part of it was changed or damaged. |
# Move data

Bring rows in from files or the clipboard, save them as files, and copy them between databases. You can also compare two tables and remove their differences.

The examples use the sample database. Select **Try sample data** on the start page to open it.

You find the commands of this chapter in three places:

- The menu of a table or view. Right-click it in the explorer, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>. **Copy to…** and **Compare data…** are in the submenu **Import and export**. For data files, they are in the menu itself.
- The **Database** menu, which works with the selected database. It also has a submenu **Import and export**.
- **Move data** on the start page.

## What works with which source

| Source | Import, copy to | Export, copy from, compare | Change with a comparison | Undo |
| --- | --- | --- | --- | --- |
| ReactiveDB | Yes | Yes | Yes | Yes |
| ReactiveDB, opened for reading only | No | Yes | No | No |
| SQLite, PostgreSQL, MySQL, MariaDB, SQL Server | Yes | Yes | Yes | No |
| Data files, backups, database links | No | Yes | No | No |

The database user of a server needs the permission to read, and also to create or change tables when you import or copy.

## Import a file into a new table

1. Select the database in the explorer.
2. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>I</kbd>, or choose **Import data…** in the **Database** menu.
3. Select **Files…** and choose one or more files. You can also type or paste a path into the first box, or drop files on the window while a database is selected.
4. Look at the preview, which shows the first 50 rows as they will be stored. If something is wrong, [change how the file is read](#change-how-a-file-is-read).
5. Check **Table name**. The name of the file is suggested.
6. Check the [names, types and key](#choose-columns-types-and-the-key) of the columns.
7. Select **Import**.

A line above the buttons counts the rows and shows how much of the file is read. **Cancel** stops the import, and nothing of it is stored. At the end you see a message such as **Stored 400 rows in customers_new**, and the new table opens.

The application reads CSV and other text with separators, JSON, JSON Lines, Parquet, ORC, Avro, Arrow and Excel workbooks. Text and JSON can be compressed: `.gz`, `.zst`, `.br` or `.zz` after the normal ending, such as `orders.csv.gz`.

![The import dialog with the path of customers.csv, the first rows of the file, and the name, type and key of each column of the new table customers_new](images/import-file.png)

### Import several files, a folder or the sheets of a workbook

- Choose several files, or select **Folder…**. The list **Rows from** then contains every file. **All 3 together (.csv)** reads the files of one kind as one table. Columns with the same name belong together, and a column that a file does not have stays empty.
- A workbook has an entry in **Rows from** for each sheet, table and named range, and the first sheet is chosen. **All 2 together (.xlsx)**, the last entry, reads every sheet as one table. To read only a part of a sheet, enter it in **Cells**, such as `B3:F200`.

### Open the files without storing them

When you drop data files on a selected database, the import offers **Open separately**. It opens the files as a source of their own, so that you can look at them and query them. See [Data files](data-files.md).

## Paste rows instead of choosing a file

This is the fastest way for rows from a spreadsheet, a mail or a web page. Try it with these three lines:

```text
id,name,city
501,Ada Moreau,Paris
502,Ben Fischer,Berlin
```

1. Copy the lines.
2. Select the database and press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>I</kbd>.
3. Select **Paste**. The text appears below the first box, and you can still change it. The preview follows while you type.
4. Enter a **Table name** and select **Import**.

To return to files, type a path in the first box.

## Add rows to an existing table

1. Right-click the table, such as `customers`, and choose **Import data…**. **Into** then says **Existing table**.
2. Choose the file, or paste the lines of the example above.
3. In **Rows**, choose what happens:

| Choice | Result |
| --- | --- |
| **Add all rows** | Every row is added. A key that is stored already stops the import. |
| **Update existing rows and add new ones** | A row with a known key gets the new values, and the other rows are added. Columns that the file does not have keep their values. |
| **Add only rows with a new key** | Rows with a known key are skipped. |
| **Replace all rows of the table** | The table is emptied first. You are asked before this happens. |

4. Check in **To** which column of the table receives each column of the file. Columns with the same name are chosen for you.
5. Select **Import**.

Everything is stored in one transaction. If the import fails or you cancel it, the table is as it was before.

![The import dialog with three pasted lines, which update the existing table customers](images/import-existing.png)

## Change how a file is read

The application finds these settings itself. The preview shows the effect of every change at once.

| Setting | When to change it |
| --- | --- |
| **Character between fields** | All values stand in one column. Choose another character or type one. |
| **Column names in the first row** | The first row holds data, or the names appear as a row. |
| **More options** | Shows the settings below. |
| **Encoding** | Letters such as é or ß look wrong. |
| **Dates and numbers** | Days and months are exchanged, or a comma is not read the way it was meant: `1,234` can be one thousand or a little more than one. Choose the language in which the file was written. |
| **Text for missing values** | The file writes something like `NA` or `NULL` for a missing value. |
| **Lines to skip at the start** | The file begins with a title or a note. |
| **Quote** | Texts stand between single quotes. |

These settings exist for text. Other formats store them in the file. When you change a setting, the names, types and boxes that you changed in the list of columns stay.

## Choose columns, types and the key

The list below the preview has a row for each column.

- Clear the box in **From** to leave a column out. **All** and **None** change every box.
- In **To**, enter the name of the new column, or choose the column of an existing table.
- In **Type**, choose what the new column stores. Codes with leading zeros, such as `00712`, are read as text. Numbers can have separators for thousands, such as `1,234.50`.
- Mark the columns in **Key** that identify a row. A new table receives them as its primary key. For an existing table, they decide which rows count as the same. In MySQL and MariaDB, a text column that you mark becomes `VARCHAR(255)`, because longer texts cannot be a key there. In SQL Server, it becomes `nvarchar(450)`.

The types are found with the first 1,000 rows of the file. When a later row does not fit, the message names the row and the column.

## Decide what happens with wrong rows

**Rows that do not fit** has two choices:

- **Stop and store nothing** ends at the first wrong row and tells its number, its column and the reason.
- **Leave them out and list them** stores all other rows. The window **Rows that were left out** then shows each wrong row with its problem. Select **Copy list** to correct them in another program. The list holds up to 1,000 rows, and all of them are counted.

A row does not fit when a value has the wrong type, is too long or too large, or is missing where the table needs one. A row with the same key as an earlier row of the file does not fit either.

A key that the table has already stops the import in both cases. Choose **Add only rows with a new key** in **Rows** to skip such rows.

## Take back an import

In ReactiveDB, an import into an existing table can be taken back like any other saved change: choose **Undo: Import into customers** in the **Database** menu. See [Take back saved changes](tables.md#take-back-saved-changes). To take back an import into a new table, delete the table.

On other sources the application cannot take an import back. Make a backup first, or import into a new table and [compare it](#compare-two-tables) with the old one.

## Export rows

1. Right-click a table or view and choose **Export rows…**. For a query, run it and select **Export…** above the text. The keys are <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>E</kbd> for both.
2. Choose the **Format**.
3. Check the path in **Save to**. Enter the full path when you type another one, or select **Browse…**. The extension follows the format.
4. Select **Export**.

Try it with `orders` and **Excel workbook (.xlsx)**. The window **Export finished** shows the file, its rows and its size. Select **Open folder** to see it in the file manager, or **Copy path**. When an export takes longer than five seconds, you can continue to work, and a message at the bottom tells when it is ready. **Show the latest exported files** in **Search commands** opens the window again.

A file appears only when it is complete. When you cancel the export or it fails, no partial file remains and an earlier file keeps its content.

![The export dialog of the table orders with the format Excel workbook, the path of the file and the list of columns](images/export-rows.png)

### Choose a format

| Format | Good for |
| --- | --- |
| **CSV**, **Tab-separated text** | Almost every program. Types are lost. |
| **Excel workbook** | Spreadsheets. Numbers, dates and times keep their type. More than 1,048,575 rows continue on further sheets. |
| **JSON**, **JSON Lines** | Programs and web services. JSON Lines has one object in each line. |
| **Parquet**, **ORC**, **Avro**, **Arrow** | Analysis tools and large tables. Every type is stored in the file. |
| **SQL script** | Storing the rows in another database without a connection to it. |
| **Markdown table**, **Web page** | Documents, wikis and mails. |

### Change what is written

The form shows only the options that the chosen format has. Some of them appear after you select **More options**.

| Option | What it does |
| --- | --- |
| **Replace existing files** | Overwrites a file with the same name. Without it, the export stops before it writes anything. |
| **Rows** | Appears for a query whose rows you see only in part. **All rows** runs the query again, and **Only the 1,000 rows already received** saves what you see. |
| **Columns** | Clear the columns that you do not need. The arrows, or <kbd>Alt</kbd>+<kbd>Up</kbd> and <kbd>Alt</kbd>+<kbd>Down</kbd>, change their order. |
| **Rows in each file** | Divides a long result into numbered files. |
| **Character between fields**, **Column names in the first row** | The form of CSV files. |
| **Filter buttons and striped rows** | Makes the rows of a workbook a table in Excel, so that you can sort and filter them there. |
| **Text for missing values** | Is written where a value is missing. |
| **Dates and times**, **Decimal numbers** | The way in which text files and pages write them. |
| **Compression** | Makes the files smaller. Text gets the ending `.gz` or `.zst`. Arrow files are not compressed at first, because some programs cannot read compressed ones. |
| **Rows in a row group** | Parquet only. Larger groups make smaller files and need more memory. |
| **Keep decimal numbers exact** | Clear it when another program cannot read exact decimal numbers. They then become floating-point numbers. |
| **Write each value on its own line** | JSON that people can read. |
| **SQL for** | The database that will run the script. |
| **Create the table first** | Adds the statement that creates the table. |

### Texts that look like formulas

An export writes every value as it is in the table. In a CSV or tab-separated file, Excel and other spreadsheet programs take a text that starts with `=`, `+`, `-` or `@` for a formula, and calculate it when you open the file. If other people can write into the table, such a formula can do harm.

Use **Excel workbook** when you want to open the rows in a spreadsheet. There these values are texts and never formulas. To read a CSV file safely in Excel, choose **Data** > **From Text/CSV** there and give the column the type **Text**.

In a **Markdown table** and a **Web page**, all values are texts too. Tags, links and scripts in a value are shown and have no effect.

## Export several tables

1. Select the database, open the **Database** menu, and choose **Import and export**, then **Export several tables…**.
2. Clear the tables and views that you do not need.
3. Choose the **Format** and the **Folder**.
4. Select **Export**.

Each table becomes a file with its name. For Excel workbooks and SQL scripts, **Put every table into one file** writes a single file with the name of the database. A workbook then has a sheet for each table. A script creates the tables with their keys and indexes, but without the references between them. To keep the references, [copy the tables](#copy-several-tables-or-a-whole-database) instead.

## Copy a table or result to another source

You can copy from every open source to every open database, also between different products. Types are translated. ReactiveDB, PostgreSQL, MySQL and MariaDB keep times to the microsecond, so a copy from SQL Server can lose the last digit of a time.

1. Open both sources.
2. Right-click the table or view, and choose **Import and export**, then **Copy to…**. For a query, run it first and choose **Copy to…** in **Search commands**.
3. In **To**, choose the destination.
4. Continue as with an [import](#import-a-file-into-a-new-table): choose a new or existing table, the columns, and what happens with rows that do not fit.
5. Select **Copy**.

**Create keys, checks and indexes** also copies these parts of the table. If something cannot be copied, such as a default value that the other product does not understand, the window **What differs from the source** names it.

To copy a table inside the same database, choose this database in **To** and enter another **Table name**.

## Copy several tables or a whole database

This moves a database from SQLite, PostgreSQL, MySQL, MariaDB or SQL Server to ReactiveDB, or the other way around.

1. Open the source and the destination. [Create a database](opening-sources.md#create-a-database) first when you need a new one.
2. Select the source, open the **Database** menu, and choose **Import and export**, then **Copy tables to…**. All tables and views are selected.
3. Choose the destination in **To**. Enter another **Schema**, or leave it empty for the usual one.
4. Clear the tables that you do not need. A view becomes a table with its present rows.
5. In **Tables that exist already**, choose what happens to tables with the same names: **Stop and copy nothing**, **Keep them as they are**, **Add the rows** or **Replace all of their rows**.
6. Select **Copy**.

You can also start at the destination: select it, and choose **Copy tables from another source…** in the same submenu.

The tables are copied one after the other. A table comes after the tables that it refers to. **Create keys, references and indexes** keeps the connections between the tables, and columns that number new rows continue after the highest number.

The first row that does not fit stops the copy, and the new tables are removed again. Rows that existing tables have received by then stay. **Replace all of their rows** asks first, and then empties tables that refer to each other before it copies the first row. When such a copy fails, a message names the emptied tables. In ReactiveDB you can [take this back](tables.md#take-back-saved-changes). With **Leave out rows that do not fit**, the other rows are copied and the rows that were left out are listed.

Procedures, triggers, users and the SQL text of views are not copied.

![The dialog that copies all tables and views of sample shop 1 to sample shop 2](images/copy-tables.png)

## Save a ReactiveDB database as a folder

A folder with JSON or CSV files can be read without this application and can be kept in version control. For a daily copy, [back up the database](administration.md#back-up-a-database) instead, which is faster.

1. Select the ReactiveDB database, open the **Database** menu, and choose **Import and export**, then **Export database as a folder…**.
2. Choose where to create the folder, and its name. The folder must not exist yet.
3. Choose the **Format of the rows**. **JSON (keeps every type)** works for every table. **CSV** and **Parquet** are smaller, but they do not store some types. The form says so.
4. Select **Export**.

The folder has a file for each table and a file with the definitions of the schemas, types, tables with their keys and indexes, views, sequences and macros, and the roles with their rights. Temporary tables are not included. A view that no longer matches its tables stops the export, and the message names it.

To read it again:

1. Choose **Import database folder…** in the **Open** menu.
2. Enter the **Folder with the exported database**.
3. In **Import into**, choose **A new database file** and check its path, or choose an open ReactiveDB database.
4. Select **Import**.

The new database opens at the end. The import stops when a file is missing, or when the open database already has a table of the same name.

The application reads only the files of this folder. When somebody has changed `manifest.json` so that it names a file in another place, or when a file in the folder is a link, a message says so and nothing is imported. The name of the folder cannot contain `*`, `?`, `[` or `{`, and the folder cannot be directly on a drive, such as `C:\shop`.

## Publish a file to the web

You can upload a finished export, or any other file, to a web server or S3 storage that accepts uploads.

1. Select **Tools** > **Publish a file to the web…**. After an export of one file, you can also select **Publish to the web…** in the window **Export finished**.
2. Choose the **File to publish**.
3. Enter the **New address of the file**, such as `https://example.com/data/sales-2026-01.parquet`. For private storage, enter a presigned address for uploading.
4. Check the **New address of the manifest**. The application suggests the address of the file with `.manifest` at its end. For a presigned address, you need a second one for the manifest.
5. Select **Publish**, or press <kbd>Enter</kbd>.

The window **The file is published** shows both addresses. Select **Copy addresses** to send them to your readers. They enter the first one in [Open from the web](opening-sources.md#open-a-file-from-the-web), and the second one there under **More options**.

The manifest is a small file that is uploaded last. Readers who use it never open a file that is incomplete or was changed later.

![The form with the file to publish, its new address on the web and the address of its manifest](images/publish-a-file.png)

An existing file is never replaced. When there is a file at one of the addresses, nothing is uploaded. Use a new name for every version. You cannot undo a publication here. Remove the two files with the tools of your storage.

When the connection is lost at the end, the server may have the file although its answer did not arrive. The application then asks the server and tells you the result:

| Message | What it means |
| --- | --- |
| **The server did not accept the file, and nothing was published** | Correct the problem, and publish again with the same addresses. |
| **The file was stored, but its manifest was not** | Readers who use the manifest do not see the file. Publish again with new addresses. |
| **The server did not confirm the upload** | The file may be published or not. Ask the owner of the storage before you repeat it. |
| **Canceled. The server may have stored the file already** | You stopped the upload after it had started. Use new addresses for the next attempt. |

The upload must be complete within 30 seconds, so a large file needs a fast connection. Close a database before you publish it. When its latest changes are in other files, a message asks you to publish a copy.

## Compare two tables

Find out which rows two tables do not share, and which values differ. The two sides can be tables, views, a query, a data file, a [backup](administration.md#back-up-a-database) or a [snapshot](administration.md#keep-the-present-state-before-a-change), also from different products.

Try it with two sample databases:

1. Select **Try sample data** on the start page twice. The explorer then shows **sample shop 1** and **sample shop 2**.
2. Select **sample shop 2** and press <kbd>Ctrl</kbd>+<kbd>N</kbd>. Enter `UPDATE customers SET city = 'Rome' WHERE id IN (3, 4)` and press <kbd>F5</kbd>.
3. Right-click `customers` in **sample shop 1**, and choose **Import and export**, then **Compare data…**. The table with the same name in the other database is chosen for the right side.
4. Check **Columns that identify a row**. The primary key is chosen. The comparison uses it to find the partner of each row. For a table without a key, choose columns whose values together identify a single row, or the comparison stops at the first repeated ones.
5. Clear the columns in **Columns to compare** whose differences do not matter, such as the time of the last change. SQL Server writes the values of a `rowversion` column itself, so they always differ. Such a column is not chosen at first.
6. Select **Compare**.

The page lists every difference. A changed cell shows the left and the right value, such as **Oslo → Rome**, and is marked at its edge. The line above the list says how many rows each side has and how many are equal.

![The differences of two customers tables, where two changed cities show the left and the right value](images/compare-tables.png)

| Button | What it does |
| --- | --- |
| **Only left**, **Only right**, **Changed** | Shows or hides rows that only one side has, and rows with different values. The buttons also count them. |
| **Compare again** (<kbd>F5</kbd>) | Reads both sides again. |
| **Cancel** (<kbd>Esc</kbd>) | Stops a long comparison. The differences found so far stay. |
| **Settings…** | Changes the tables, the key or the columns. |
| **Make equal…** | [Changes one side](#make-two-tables-equal). |
| **Export…** | Saves the listed differences as a file with the values of both sides. |

### Compare with a file, a backup or a query

- For a file, a folder or a backup, choose **Another file, folder or backup…** in **Left source** or **Right source** and enter its path.
- For a query, run it and choose **Compare data…** in **Search commands** or in the **Tools** menu. Its result is then the left side.
- When you took a [snapshot](administration.md#keep-the-present-state-before-a-change) of a ReactiveDB database, **Left version** or **Right version** appears. Choose **Current rows** or the snapshot.

## Make two tables equal

1. [Compare the tables](#compare-two-tables).
2. Hide the kinds of differences that you want to keep, or select some rows. Nothing is selected any more after you show or hide a kind or compare again.
3. Select **Make equal…**.
4. In **Table to change**, choose the side that receives the rows and values of the other side.
5. In **Differences**, choose all rows in the list or only the selected ones.
6. In **How**, choose **Change the table now, in one transaction**. **Write a script and change nothing** opens the SQL statements in a query page, so that you can check and run them yourself.
7. Select **Continue**, read what will happen, and select **Change**.

The comparison runs again and shows what is left. If somebody changed one of the rows in the meantime, nothing is stored and you are asked to compare again.

To take the change back in ReactiveDB, select **Undo the change**. On other sources the question before the change says that it cannot be undone here.

A side can be changed when it is a table with a primary key in a database that accepts changes. Queries, files, backups and snapshots stay as they are.

## Limits

- One change from a comparison has at most 100,000 differences. For more, replace the rows of the table with **Copy to…**.
- A folder offers its first 200 data files for an import.
- An Excel workbook is read when its unpacked content is at most 128 MiB. Save larger sheets as CSV.
- A cell of a workbook holds at most 32,767 characters. Longer texts are shortened, and a message tells how many.
- An ORC file has at most 1,024 columns.
- Lists, structures and maps keep their form in JSON and JSON Lines files. The other formats contain them as JSON text.
- Numbers keep up to 38 digits. A number with more digits must be stored as text.
- Whole databases can be exported to a folder and read from it only for ReactiveDB.

## All keys

| Key | Action |
| --- | --- |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>I</kbd> | Import data |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>E</kbd> | Export rows |
| <kbd>Space</kbd> | Select or clear a column or table in a list |
| <kbd>Alt</kbd>+<kbd>Up</kbd>, <kbd>Alt</kbd>+<kbd>Down</kbd> | Move a column in a list |
| <kbd>F4</kbd> | Open a drop-down list |
| <kbd>F5</kbd>, <kbd>Esc</kbd> | Compare again, stop the comparison |
| <kbd>Enter</kbd>, <kbd>Esc</kbd> | Start the action of a dialog, close it. On a drop-down list, <kbd>Enter</kbd> opens the list |
