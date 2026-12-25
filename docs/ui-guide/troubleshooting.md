# Troubleshooting

A message says what went wrong and, where possible, what to do next. This chapter helps when the message is not enough, or when there is none.

An error stays at the bottom of the window until you close it. Select **Details** beside it to read the original message of the source, or **Copy** to copy it. After a failed query, the message is below the editor, and **Show in editor** goes to the place of the mistake.

## Open and connect

| Problem | What to do |
| --- | --- |
| "This database is already open here or in another program" | Only one program can use a `.dbrx` file at a time. Close it there, or open a copy: see [Open a database that another program uses](opening-sources.md#open-a-database-that-another-program-uses). Before you check a file for damage, close it here as well. |
| A ReactiveDB file is damaged | A dialog offers what you can do. See [Recover a damaged database](opening-sources.md#recover-a-damaged-database). |
| "The file of … was moved, renamed or deleted" | The application still has the tables of the database. Select **Cancel**, and [back up the database](administration.md#back-up-a-database) before you close it. |
| "already exists. Open it instead" | **New** never replaces a file. Use **Open**, or choose another name. |
| "contains no supported data files" | The folder has none of the [supported files](data-files.md#what-works-with-which-files). For a Delta Lake or Iceberg table, choose the folder of the table itself. |
| "outside its directory" | A Delta Lake or Iceberg table must be complete in one local folder. Copy all of it. |
| "The server cannot be reached" | Check the address and the port. Ask whether a firewall is between you and the server. **Cancel** beside the progress stops waiting. |
| "The secure connection was refused" | The certificate of the server is not trusted or belongs to another name. See [Connect to a server](opening-sources.md#connect-to-a-server). |
| "This computer does not trust the certificate of the server" | SQL Server writes its own certificate when nobody installed one. [Connect to SQL Server](opening-sources.md#connect-to-sql-server) explains the two solutions. |
| "The connection was lost" | Select **Database** > **Reconnect**. |
| A file is read in the wrong way, for example with strange letters or everything in one column | [Change how a text file is read](data-files.md#change-how-a-text-file-is-read). |
| A file from the web or S3 storage does not open | The table below [Open a file from the web](opening-sources.md#open-a-file-from-the-web) explains every message. |
| Another file does not open | See [When something does not work](data-files.md#when-something-does-not-work) for data files. |

## Look at data and change it

| Problem | What to do |
| --- | --- |
| Rows cannot be edited | The reason is below the rows. Most often the table has no primary key. The guided task [Number the rows of a table](questions-and-guided-tasks.md#number-the-rows-of-a-table) adds one. |
| A button or command is missing | It does not work with the selected source. The chapters have a table of what works where, for example [for queries](queries.md#what-each-source-supports) and [for tables](design.md#what-works-where). |
| A new table is missing in the explorer | Another program may have created it. Select the source, and press <kbd>F5</kbd>. |
| The explorer shows **Retry** in place of tables | The source did not answer when they were read. Select **Retry** when it can be reached again. |
| A saved change was a mistake | [Take it back](tables.md#take-back-saved-changes), or [go back to an earlier version](administration.md#go-back-to-an-earlier-version). |
| "This row was changed meanwhile" | Somebody else changed the same row after you read it. [Choose which values to keep](tables.md#when-somebody-else-changed-the-same-row). |
| "changed again since then, so nothing was undone" | The rows of a guided task were changed after it. Change them back by hand, or [go back to an earlier version](administration.md#go-back-to-an-earlier-version). |

## Run queries

| Problem | What to do |
| --- | --- |
| "Open a database or data file first" | Most commands need a source. Open one, or select **New** > **Sample data** or **New in-memory database** to try something. |
| "There is no table or view named …" | Check the name in the explorer. For a table of another schema, write the schema before the name, such as `sales.orders`. |
| Fewer rows than expected | The query stopped at the limit above the editor. See [Show more rows](queries.md#show-more-rows). Exports always contain every row. |
| "The database was changed at the same time, so nothing was saved" | Run the statement again. |
| A query is slow | [Find out why](charts-and-dashboards.md#find-out-why-a-query-is-slow). |
| **Live** is missing | Only ReactiveDB databases have it. |
| The saved queries, questions or settings are gone | Their file was damaged. The application keeps it with the ending `.unreadable` in the [folder of the settings](window-and-keyboard.md#settings). |

## Import and export

| Problem | What to do |
| --- | --- |
| An import stops at a value that does not fit | The message names the row and the column. Change the type of the column, or choose [what happens with wrong rows](moving-data.md#decide-what-happens-with-wrong-rows). |
| Numbers such as `00123` lose their zeros | Import the column as text. See [Choose columns, types and the key](moving-data.md#choose-columns-types-and-the-key). |
| "Only a script made of queries can be exported" | Exporting can run the script again. Export a `SELECT` on its own. |
| An upload fails | The table below [Publish a file to the web](moving-data.md#publish-a-file-to-the-web) says what the server has now. |
| "The selection has … cells" | Copy fewer cells, or [export the rows](moving-data.md#export-rows). |

## Memory and speed

| Problem | What to do |
| --- | --- |
| The application uses much memory | A ReactiveDB database is in memory while it is open. Close sources that you do not need. See [How much memory the application uses](window-and-keyboard.md#how-much-memory-the-application-uses). |
| The disk becomes full | Large results are kept in temporary files. Close them, or lower **Temporary disk space for results** in the settings. |
| Something takes long | Its progress and **Cancel** are at the bottom of the window. You can continue to work in the meantime. |

## Open files with a double-click

| Problem | What to do |
| --- | --- |
| Another program opens | Start ReactiveDB.UI once. On Windows, choose it under **Apps** > **Default apps**. |
| "Start the ReactiveDB.UI executable directly" | Start the built program instead of `dotnet run`. See [Create a package](../ReactiveDBUI.md#run-it). |

## Get help

Report a problem at [ChrisPulman/ReactiveDB issues](https://github.com/ChrisPulman/ReactiveDB/issues). Include the message with its details, your operating system and the steps that lead to it. Do not include passwords or private data.
