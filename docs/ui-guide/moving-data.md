# Import and export data

Import turns a data file into a table. Export saves the result of a query as a file. Together they move data between any two sources.

## Import a data file

You can import into ReactiveDB, SQLite and server databases.

1. Select **Import…** above the editor. You can also right-click the source and select **Import a data file…**.
2. Choose the file. All types in [the list of data files](opening-sources.md#open-a-database-or-data-file) work.
3. In **Rows to import**, choose the table. An Excel workbook has one entry for each sheet.
4. In **New table**, enter a name for the table.
5. Select **Import**.

![The import dialog](images/import.png)

The dialog counts the rows while they arrive. Press <kbd>Esc</kbd> to stop. When it is finished, the message at the bottom shows how many rows were imported, and the new table is in the explorer.

Good to know:

- Import always creates a new table. To add rows to an existing table, import into a new table, and then run `INSERT INTO products SELECT * FROM new_table;`.
- Column types come from the first 1,024 rows. If a later row does not fit, the import stops, names the row and the column, and removes the table.
- Column names become simple names. Spaces and other characters turn into underscores, so `Unit price` becomes `Unit_price`. This applies to ReactiveDB databases. SQLite and servers keep the original names.
- In a ReactiveDB database, the table name can have letters, digits and underscores. The import is one transaction: the table appears complete or not at all.
- In SQLite and on a server, a partly filled table can remain if the application is ended during the import. Remove it with `DROP TABLE`.

## Export a result

1. Run the query that you want to save.
2. Select **Export…**.
3. Choose the file type, a folder and a name, and save.

The application runs the query again and writes every row, even when the results show only the first 1,000. Rows go straight to the file, so large results do not fill the memory. The message at the bottom names the file when it is complete. Select **Cancel** beside the progress to stop. An unfinished export leaves no file behind.

| Type | Ending | Good for |
| --- | --- | --- |
| CSV | `.csv` | Spreadsheets and most other programs |
| JSON | `.json` | Web applications and scripts |
| JSON Lines | `.jsonl` | Logs and large JSON files |
| Excel workbook | `.xlsx` | Microsoft Excel and LibreOffice |
| Parquet | `.parquet` | Analysis tools and large tables |
| Arrow | `.arrow` | Data science tools |
| Avro | `.avro` | Data pipelines |

Choose the type in the list of the save dialog, or type a name with the matching ending, such as `stock.xlsx`. An Excel sheet can hold at most 1,048,576 rows.

Some values are saved as text, because the application does not write them in another form:

| File | Saved as text |
| --- | --- |
| Arrow | Exact decimals, UUIDs |
| Parquet | Exact decimals, times, timestamps |
| Avro | Exact decimals, dates, times, timestamps, UUIDs |
| Excel | Dates without a time, times, UUIDs, binary values |

Only a script made of queries can be exported, because it runs again. To save rows that a script changed, run a separate `SELECT` and export that.

## Copy a table to another database

1. Open both databases.
2. Double-click the table in the first database.
3. Select **Export…** and save an **Arrow** file.
4. Right-click the second database, select **Import a data file…** and choose that file.

This works between all databases, for example from SQL Server to ReactiveDB or from ReactiveDB to SQLite. Keys, indexes and views are not part of the file.

Check the column types in the explorer. To get other types or a key, create the final table yourself and convert the values. This example uses an imported table with the name `imported`:

```sql
CREATE TABLE prices (id INTEGER PRIMARY KEY, name VARCHAR, price DECIMAL(10, 2));
INSERT INTO prices SELECT id, name, CAST(price AS DECIMAL(10, 2)) FROM imported;
DROP TABLE imported;
```
