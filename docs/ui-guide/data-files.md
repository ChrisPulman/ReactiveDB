# Data files and lake tables

Open CSV, JSON, Parquet, Excel, Avro, ORC and Arrow files, and Delta Lake and Iceberg tables, and query them without importing them first. This chapter shows how to find out what is inside a file, how to change the way it is read, how to read many files as one table, and how to look at older versions of a lake table.

Nothing in this chapter changes a file. Every file is read where it is.

To follow the steps with your own copy of the sample data, open the sample database, [export](moving-data.md#export-rows) its table `orders` as CSV and as Parquet into an empty folder, and open that folder.

## What works with which files

| Files | Details | Change how it is read | Older versions | Read several as one table |
| --- | --- | --- | --- | --- |
| CSV, TSV, delimited `.txt` | Yes | **Text options…** | No | Yes, UTF-8 only |
| JSON, JSON Lines | Yes | **JSON options…** | No | Yes |
| Parquet | Yes | **Read only some columns…** | No | Yes |
| ORC | Yes | **Read only some columns…** | No | Yes |
| Avro | Yes | **Read with another schema…** | No | Yes |
| Arrow | Yes | No | No | Yes |
| Excel | Yes | No | No | No |
| Delta Lake, Iceberg | Yes | No | **Open at a version…** | No |

CSV and JSON files can be compressed: `.gz`, `.zst`, `.br` or `.zz` after the normal ending, such as `orders.csv.gz`.

You can filter, sort and total every file in the table with [SQL queries](queries.md). CSV, JSON and Parquet files of one folder can be joined in such a query. To join any other file, a lake table or a file of another folder, open the sources and choose **Combine sources…** in the **Open** menu. See [Combine tables from several sources](opening-sources.md#combine-tables-from-several-sources).

## See what is inside a file

1. In the explorer, select a file and press <kbd>Enter</kbd>, or double-click it.
2. Select **Details** at the top of the page.
3. Choose a list on the left. It starts with **Overview**: the format, the size, the number of rows and similar facts.

You see one list at a time. The complete text of the selected cell is shown below the list. Select a column heading to sort the list: once for ascending, again for descending, and a third time for the original order. Press <kbd>F5</kbd> to read the file again.

With the keyboard, press <kbd>F6</kbd> to move between the list selector and the rows, and use the arrow keys to choose a list. The usual keys for [copying values](queries.md#copy-values) work here too.

![The details of orders.parquet with the size and the smallest and largest value of each column chunk](images/file-details.png)

| Files | Lists |
| --- | --- |
| CSV, TSV | **Options** (in use and detected), **First lines** as they are in the file, **Rejected lines** |
| JSON | **First lines** as they are in the file |
| Parquet | **Row groups**, **Columns** with sizes and smallest and largest values, **Column chunks** with encodings and compression, **Schema**, **Metadata**, **Bloom filters** |
| ORC | **Stripes**, **Columns** with statistics when the file has them, **Schema** |
| Avro | **Schema**, **Schema as JSON**, **Metadata**, **Blocks**. A converted entry also has **Schema in use** |
| Arrow | **Columns**, **Batches** |
| Excel | **Worksheets** with the rows and columns in use, **Tables**, **Names** |
| Several files as one table | **Files**, **Partitions**, **Options** |
| Delta Lake | **Versions**, **Files**, **Partitions**, **Schema**, **Settings** |
| Iceberg | **Snapshots**, **Branches and tags**, **Files**, **Schema**, **History**, **Settings** |

A list that needs a pass over the whole file is read when you choose it. The line below the list shows the progress. Select **Stop** to end it. A list shows at most 100,000 rows and says so when there are more.

Buttons beside the list selector offer what suits the file, such as **Text options…** or **Open at a version…**. **Save as another format…** writes the rows to a new file, as described in [Export rows](moving-data.md#export-rows).

## Change how a text file is read

ReactiveDB finds the character between the fields, the column names, the types and the encoding by itself. Change them when columns are in one piece, when numbers look like text, or when a query stops with an error about a line.

1. Right-click the file, and select **Text options…**. In the **Details** section, there is a button with the same name.
2. Change an option. **First rows** shows the result at once, and the line below it tells how many rows and columns there are, or why the options do not fit the file.
3. Select **Apply**.

The explorer, an open page of the file and new queries use the new options until you close the source. The open page starts again, so its filters are gone. A query that you already wrote keeps its text. To go back, open the dialog again and select **Use detected options**, then **Apply**.

![The text options of orders.csv with the first rows, the character between fields and the quote](images/text-options.png)

| Option | Meaning |
| --- | --- |
| **Character between fields** | Choose one from the list, or type any other single character |
| **Quote** | The character around fields that contain a line break or the character between fields |
| **A quote inside a quoted field is** | **Written twice**, or **Written after a backslash** |
| **Column names in the first row** | Clear it when the first line already holds values. The columns then get the names `column0`, `column1` and so on |
| **Lines to skip at the start** | For titles or remarks above the table |
| **Text for missing values** | For example `NULL` or `n/a` |
| **Column types** | **From the first rows** is fast. **From the whole file** is slower, but right when later rows hold other kinds of values. **Every column is text** keeps leading zeros. **Written below** uses the names and types that you write |
| **Names and types** | One line for each column, such as `price: DECIMAL(10,2)`. It starts with the names and types from the preview |
| **Lines that do not fit the columns** | **Stop with an error**, **Fill missing fields at the end**, or **Leave them out** |
| **Encoding** | **UTF-8**, **UTF-16 (Unicode text)** or **Windows Western European** |

Below the options you see the SQL that reads the file with them. You can use it in your own queries.

### Find the lines that do not fit

1. Open the file, and select **Details**.
2. Choose **Rejected lines**.

The list shows the number of the record, the field, the problem and the text. You see it whatever you chose for **Lines that do not fit the columns**, so you can look before you decide. All lines are counted and the first 1,000 are shown. The list is not available for several files that are read as one table.

## Read JSON objects as a whole

1. Right-click a JSON file, and select **JSON options…**.
2. Under **Read each object as**, choose one of these:
   - **One column for each member**. Nested objects and lists stay together in one value.
   - **One column for each member, also of late objects**. In a file larger than 8 MiB, a member that first appears after 10,000 objects otherwise stops the query with a message. This choice reads the whole file before the first row appears.
   - **One column with the whole object**. This helps when every object is different, or when you want to use JSON functions in SQL.
3. Select **Apply**.

## Read several files as one table

When a folder has at least two CSV, JSON or Parquet files, the explorer already lists the files of each format together under a pattern such as `**/*.csv`. To choose the files yourself:

1. Right-click the folder in the explorer, and select **Queries**, then **Query files as one table…**. The command is also in the **Database** menu.
2. Under **Files**, choose one of these:
   - **That match a pattern**. Write the **Pattern**, or choose a suggestion. `*` stands for any part of a name, `?` for one character and `**` for any folders. `2026/**/*.csv` finds every CSV file below the folder `2026`. Files that match later are included.
   - **Chosen from a list**. Check the files under **Files to read**.
3. Select **Add a column for each folder with a name like year=2026** to get the columns `year`, `month` and so on from the names of the folders.
4. Select **Add a column with the path of the file** to see where each row comes from.
5. Change the **Name of the entry** if you like, and select **Open**.

The table appears in the explorer and opens. Columns with the same name are put together. A column that a file does not have stays empty for its rows.

![The dialog that reads all files that match the pattern *.csv as one table](images/files-as-one-table.png)

- All files must have the same format. Text files must also have the same character between fields and be UTF-8.
- Compressed files can be combined when they end with `.gz` or `.zst`.
- Excel workbooks cannot be combined. [Import](moving-data.md#import-a-file-into-a-new-table) them into a database instead.
- Files that belong to a Delta Lake or Iceberg table are left out, because the table decides which of them are valid.
- Hidden files, files and folders whose name starts with a dot, and files behind links to other folders are left out.

### Folders with very many files

The explorer lists the first 5,000 data files of a folder. When there are more, a message tells you when the folder opens, and offers **Query files as one table…**. A pattern reads all of them.

## See new files

ReactiveDB looks for new, changed and removed files each time you return to its window. The line at the bottom tells what has changed. To look at once, select the folder and press <kbd>F5</kbd>.

Your options and the entries that you added stay. Tables made from a pattern include the new files. Rows that are already shown stay until you press <kbd>F5</kbd> in the table.

## Look at an older version of a Delta Lake or Iceberg table

1. Right-click the table, and select **Open at a version…**.
2. Under **Open**, choose one of these:
   - **A version from the list** (Delta Lake) or **A snapshot from the list** (Iceberg). The newest 500 are listed.
   - **A branch or tag**, when an Iceberg table has them.
   - **The table at a time**. Write a date and time of your own time zone, such as a time from the list of versions.
3. Select **Open**.

The old state opens as another entry, such as `orders_v3`. The table itself does not change. To see what changed between two versions, [compare them](#compare-two-versions).

You can also select **Details**, choose **Versions**, **Snapshots** or **Branches and tags**, select a row and press <kbd>Enter</kbd>, or select **Open selected**.

![The versions of a Delta Lake table with their time, operation and number of files](images/table-versions.png)

Iceberg rows that were deleted by position or by value are left out, as they should be. A Delta Lake table can only be read while its log is complete. When the oldest log files were already cleaned up, a message says so.

## Compare two versions

1. Right-click a Delta Lake or Iceberg table, and select **Compare versions…**.
2. Choose the **First version** and the **Second version**, and select **Continue**.
3. The next dialog shows the older version on the left and the newer one on the right. If the table has no key, choose the columns that identify a row, and start the comparison. See [Compare two tables](moving-data.md#compare-two-tables).

Both versions become entries in the explorer.

## Read only some columns

A Parquet or ORC file with hundreds of columns is easier to read, and faster, when you choose the columns that you need.

1. Right-click the file, and select **Read only some columns…**.
2. Check the columns. A field inside a structure has a name such as `place.city`, and can be chosen alone. Lists and maps can only be chosen as a whole.
3. For Parquet files with field numbers, **Find the columns by their field numbers** finds a column even when it has another name in the file.
4. Select **Open**.

The chosen columns open as another entry, such as `orders_columns`.

## Read an Avro file with other names or types

1. Right-click the file, and select **Read with another schema…**.
2. Under **New schema**, choose one of these:
   - **Rename, reorder or leave out fields**. Under **Fields**, each line is one field of the result. Write `new_name = old_name` to rename a field. Delete a line to leave the field out. Move lines to change the order.
   - **Write the schema as JSON**. Change the schema that is shown. A field that the file does not have needs a default value.
3. Select **Open**.

When the schema does not fit the file, the dialog explains why and stays open.

## Ask whether a Parquet file contains a value

Some Parquet files have Bloom filters. They tell very quickly which parts of a file certainly do not contain a value. To write such a file, select **Filters that find single values faster** when you [export rows](moving-data.md#change-what-is-written).

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Test a value…**. When the file has filters, the button is also in **Details** under **Bloom filters**.
2. Choose the **Column**, write the **Value**, and select **Test**.

The answer names the row groups that can contain the value. Upper and lower case matter.

## Use a part of a workbook

Each worksheet of an Excel workbook is a table. So is each table that somebody created in Excel with **Format as Table**: it starts below its column names and leaves out its total row, whatever else the worksheet contains. A name that refers to one fixed range of cells is a table too. The explorer shows the sheet and the range beside its name. Choose **Tables** or **Names** in the **Details** section to see every table and every name, where it is valid, and whether it can be read as a table. Names with formulas cannot.

## Remove an entry that you added

Older versions, chosen columns, converted files and tables from several files stay until you close the source. To remove one earlier, right-click it and select **Remove from list**. The files stay as they are.

## Open very large or suspicious files

A file opens at once, whatever its size, because rows are read when you look at them. Moving far down, counting rows and sorting need a pass over the file, except that Parquet and ORC files store their number of rows. For a file of several gigabytes, that takes a minute or more. You can cancel it at any time.

Damaged or hostile files can hold far more data than their size suggests. When a compressed text file, a Parquet file or an Arrow file holds more than 4 GB and more than 200 times its size, or an unusual number of values, reading stops with the question **Read … without a limit?**

- Select **Read without a limit** when you trust the file.
- Select **Cancel** to leave it. You are not asked again. To read it later, right-click the file and select **Read without a limit**.

## When something does not work

| Message or problem | What to do |
| --- | --- |
| A line has more or fewer fields than the first one | Open **Text options…**, and choose what happens to **Lines that do not fit the columns**. When several files are read as one table, one of them can have another character between fields: open the files alone |
| Every line is in one column | Open **Text options…**, and choose another **Character between fields** |
| Names look like `Ã©` | Open **Text options…**, and choose another **Encoding** |
| A text in quotes does not end | Open **Text options…**, and choose another **Quote**, or leave out the lines that do not fit |
| A file "can only be read by a SELECT of its own" | Join it with **Combine sources…** in the **Open** menu |
| "Queries do not follow links" | A file with `*`, `?` or `[` in its name cannot be read beside a link. Rename the file |
| "cannot be read" beside a file | The file is damaged or not complete. Open **Details** to see the reason |
| "The compressed file ends too early" | The file was not copied completely. Copy or download it again |
| The file is no longer in the list | It was moved or deleted. Put it back, and return to the window |
| No data file in the folder matches the pattern | Patterns start in the opened folder. Write `**/` in front to look in the folders below it |
