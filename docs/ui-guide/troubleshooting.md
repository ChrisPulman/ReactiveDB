# Troubleshooting

Messages appear in the line at the bottom of the window, in the results area or in the open dialog.

## Open and connect

| Message or problem | What to do |
| --- | --- |
| **This database is already open here or in another program.** | Only one program can use a `.dbrx` file at a time. Close it in the other program. Before you check a database, close it here as well. |
| **… is already open.** | The source is in the explorer. Select it there. |
| **… already exists. Open it instead, or choose another name.** | **New** never replaces a file. Use **Open**, or another name. |
| **… contains no supported data files** | The folder or file has none of the [supported types](opening-sources.md#open-a-database-or-data-file). For a Delta Lake or Iceberg table, choose the folder of the table itself. |
| **The table refers to … which is outside its directory.** | A Delta Lake or Iceberg table must be complete in one local folder. Copy all of it. |
| **Access was denied.** | Your account cannot read or write that file or folder. |
| **Enter a port from 1 to 65535.** | The **Port** field must contain only a number. |
| The connection takes long and fails | Check the host, the port and your network. Press <kbd>Esc</kbd> to stop waiting. |
| The certificate of a SQL Server is not trusted | See [Connect to a server](opening-sources.md#connect-to-a-server). |

## Run queries

| Message or problem | What to do |
| --- | --- |
| **Open a database or data file before writing a query.** | A query needs a source. Open one, or select **New** > **In-memory database**. |
| **More are available: raise the limit or export.** | The results show only the first rows. See [Show more rows](queries.md#show-more-rows). |
| **The query returned no rows.** | The query worked, but nothing matches its conditions. |
| A table is missing in the explorer | Another program may have created it. Right-click the source and select **Refresh**. |
| **The result has a geography, geometry or hierarchyid column** | Convert the column in the query, for example `SELECT place.ToString() AS place FROM shops`. |
| **The given key … was not present in the dictionary.** | The table in the message does not exist. Check its name in the explorer. |
| **A framed script requires COMMIT, ROLLBACK or ABORT.** | A script that starts with `BEGIN` must also contain `COMMIT`. Run both together. See [Change several things together](queries.md#change-several-things-together). |
| **File queries require a file transfer root.** | An in-memory database cannot read files with SQL. [Import the file](moving-data.md#import-a-data-file), or use a `.dbrx` database in the same folder as the file. |
| **Live** is missing | Only ReactiveDB databases have it. |
| The application uses much memory | Choose a smaller number of rows beside **Cancel**, and close tabs that you do not need. A ReactiveDB database is held in memory while it is open. |

## Import and export

| Message or problem | What to do |
| --- | --- |
| **Row …, column …: … does not fit …** | The value differs from the first 1,024 rows. Correct the file, or open it and [export it](moving-data.md#export-a-result) with the column converted to text, and import the new file. |
| **… contains no rows, so its columns are unknown.** | An empty file cannot become a table. Create the table with SQL. |
| **Use letters, digits and underscores for the table name.** | Choose a simpler name. A name cannot start with a digit. |
| **Only a script made of queries can be exported** | Export a `SELECT` on its own. |
| **The result is empty, so its columns are unknown.** | Export CSV or JSON instead. |
| **Wait until this finishes** | Another file operation is running. Wait for it, or select **Cancel**. |
| **The selection has … cells.** | Copy fewer cells, or export the result. |

## File association

| Problem | What to do |
| --- | --- |
| A double-click opens another program | Start ReactiveDB.UI once. On Windows, choose it under **Apps** > **Default apps**. |
| **Start the ReactiveDB.UI executable directly, rather than through dotnet** | Start the built program instead of `dotnet run`. See [Create a package](../ReactiveDBUI.md#run-it). |

## Get help

Report a problem at [ChrisPulman/ReactiveDB issues](https://github.com/ChrisPulman/ReactiveDB/issues). Include the message, your operating system and the steps that lead to it. Do not include passwords or private data.
