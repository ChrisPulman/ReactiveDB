# All commands

This list has every command of ReactiveDB.UI, what it does, its shortcut and where to find it.
Press Ctrl+Shift+P to search the same list in the application.
On macOS, use Cmd in place of Ctrl, except for Ctrl+Space, Ctrl+Shift+Space, Ctrl+Tab, Ctrl+H and Ctrl+Shift+Q, which stay as they are.

A command that does not suit the selected source, table or page is left out of the menus.
Long menus keep the commands you need most on the first level and put the others in submenus named after the sections below.

## Open

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Open | Show the rows, structure and values of this table |  | right-click a table or view |
| Overview | Show the size, health and activity of this source |  | Database |
| Show details | Show the details and the definition |  | right-click a function, right-click a key, index or other object |
| Show in structure | Show the structure of the table |  | right-click a column, right-click a key, index or other object |
| Query rows | Open an editor that selects the rows of this table |  | right-click a table or view |
| Run this operation | Run a query or command of the shared database |  | right-click a key, index or other object |
| Text options… | Change the character between fields, the column names, the types, the encoding and other ways to read this text file |  | right-click a table or view |
| Read only some columns… | Read only some columns, or fields inside a structure, as another entry |  | right-click a table or view |
| Read with another schema… | Rename, leave out or convert the fields of this Avro file, as another entry |  | right-click a table or view |
| Read without a limit | Read this file although it holds more than its size suggests |  | right-click a table or view |
| Open at a version… | Show the table the way it was at a version, snapshot, branch, tag or time |  | right-click a table or view |

## New

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| New table… | Choose the columns, keys and other parts of a new table | Ctrl+Shift+T | New, Database, right-click an attached database, right-click a schema |
| New table from a query… | Store the rows of a query in a new table |  | right-click a schema |
| New view… | Store a query that can be used like a table |  | New, Database, right-click an attached database, right-click a schema, right-click a folder |
| New sequence… | Hand out numbers, for example for new rows |  | New, Database, right-click an attached database, right-click a schema, right-click a folder |
| New function… | Store a calculation or query under a name |  | New, Database, right-click an attached database, right-click a schema, right-click a folder |
| New schema… | Keep tables that belong together apart from others |  | New, Database, right-click an attached database |
| New ReactiveDB database… | Create an empty database file |  | New |
| New in-memory database | Create a database for experiments, which is discarded when it closes |  | New |
| New SQLite database… | Create an empty SQLite file |  | New |
| Sample data | Create a small shop database in memory to explore |  | New |

## Data sources

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Open database or data file… | Open a ReactiveDB or SQLite database, or a CSV, JSON, Parquet or Excel file | Ctrl+O | Open |
| Choose the combined tables… | Add, remove and rename the tables that queries can use here |  | Database |
| Load into memory… | Copy the rows into memory, so that repeated queries do not read the source again |  | right-click a table or view |
| Read from the source again | Discard the copy in memory. Queries then read the current rows of the source |  | right-click a table or view |
| Attach again when the source opens | Choose whether this database is attached again automatically |  | right-click an attached database |
| Open folder, Delta Lake or Iceberg table… | Every data file in the folder becomes a table |  | Open |
| Open database read-only… | Open a ReactiveDB or SQLite database in which nothing can be changed |  | Open |
| Connect to a server… | Connect to PostgreSQL, MySQL, MariaDB, SQL Server, a SQLite file or a ReactiveDB database link | Ctrl+Shift+O | Open |
| Connect to a shared database… | Use queries and commands that somebody shares, with an invitation file or certificates |  | Open |
| Saved connections… | Connect to, change, duplicate or remove a saved connection |  | Open |
| Open from the web… | Download a data file or database from an https address, and open it |  | Open |
| Open from S3 storage… | Choose files of a bucket, download them, and open them as one source |  | Open |
| Combine sources… | Use tables of several open databases, files and servers in the same query |  | Open |
| Attach a database… | Use the tables of another ReactiveDB database in the same queries |  | Database |
| Attach a new database… | Create an empty database and attach it |  | Database |
| Reconnect | Connect again after the server was restarted or the network failed |  | Database |
| Connect with other settings… | Open the form with the settings of this connection |  | Database |
| Open another database of this server… | Choose a database of the same server and open it as a source of its own |  | Database |
| Save this connection… | Keep the settings under a name to connect again later |  | Database |
| Clear the list of recent sources | Forget which databases, files and servers were opened |  | command search |
| Refresh | Read the tables of the source again | F5 | Database |
| Refuse or allow changes | Protect the database from changes by this application, or end the protection |  | Database |
| Save a copy as… | Write everything that is stored now to a new database file |  | Database |
| Working folder… | Choose the folder whose files queries can read and write |  | Database |
| Choose the identifying fields again… | Change which field identifies a row of the tables that a .NET application created |  | Database |
| Forget a remembered connection… | Delete the certificate of a shared database from this computer |  | Open |
| Open SQL file… | Open a SQL script in an editor |  | Open |

## Queries

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Ask a question | Combine tables, totals and conditions without writing SQL | Ctrl+Shift+Q | Database, right-click a table or view |
| Guided tasks | Choose a task, such as a running total or finding duplicates, and only select the columns | Ctrl+Shift+G | Database, right-click a table or view |
| Find a value anywhere | Search every column of every table for a text or number |  | Database |
| Open saved question… | Continue with a question that you saved |  | Database |
| New query | Open an editor for the selected source | Ctrl+N | Database |
| Run selection or script | Run the selected text, or everything in the editor (F5) |  | query page: Run |
| Run the statement at the cursor | Run only the statement at the cursor (Ctrl+Enter) |  | query page: Run |
| Search words… | Find the rows that match words best |  | right-click a table or view |
| Find in the editor | Find text or a pattern in the editor | Ctrl+F | menu above the editor |
| Replace in the editor | Find and change text in the editor | Ctrl+H | menu above the editor |
| Format SQL | Give clauses and long lists their own lines. Words, names and values stay as they are | Alt+Shift+F | menu above the editor |
| Query files as one table… | Read all files that match a pattern, or files that you choose, like one table |  | Database |
| Save SQL | Save the text to its file or its named query | Ctrl+S | menu above the editor |
| Save SQL as… | Save the text to another file | Ctrl+Shift+S | menu above the editor |
| Save as a named query… | Named queries run with one click from the start page, the command search and the menu of their source |  | menu above the editor |
| Save rows as a table… | Store every row of the query in a new table of this or another database |  | menu above the editor, right-click a tab |
| Save as a view… | Store the query, so that the view always shows the present rows |  | menu above the editor, right-click a tab |
| Saved queries… | Search, run, rename and delete queries with a name |  | Open, Database, menu above the editor |
| Query history… | Search the scripts that were run, with their time, duration and rows | Ctrl+Shift+H | Open, Database, menu above the editor |

## Rows

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Refresh rows | Read the rows again and keep the position |  | table page: buttons, … or right-click a cell |
| Refresh rows automatically | Read the rows again whenever the database changes |  | table page: buttons, … or right-click a cell |
| Add filter | Show only rows that meet a condition |  | table page: buttons, … or right-click a cell |
| Filter by this value | Show only rows with the current value |  | table page: buttons, … or right-click a cell |
| Exclude this value | Hide the rows with the current value |  | table page: buttons, … or right-click a cell |
| Find in all columns | Show only rows that contain a text in any column |  | table page: buttons, … or right-click a cell |
| Sort by this column, ascending | Order the rows by the current column, the smallest value first |  | table page: buttons, … or right-click a cell |
| Sort by this column, descending | Order the rows by the current column, the largest value first |  | table page: buttons, … or right-click a cell |
| Show all rows | Remove the filters, the search and the order |  | table page: buttons, … or right-click a cell |
| Choose columns… | Choose the visible columns, their order and the ones that stay at the left |  | table page: buttons, … or right-click a cell |
| Show row as a form | Show the current row with all of its columns and related rows |  | table page: buttons, … or right-click a cell |
| Show SQL of these rows | Open the query of these rows in an editor |  | table page: buttons, … or right-click a cell |
| Open value… | Show the complete value, load it from a file or save it to one |  | table page: buttons, … or right-click a cell |
| Go to referenced row | Open the row of another table to which this row refers |  | table page: buttons, … or right-click a cell |
| Rows that refer to this row | Open the rows of another table that refer to this row |  | table page: buttons, … or right-click a cell |
| Fill with sample data… | Add invented rows that fit the columns, keys and conditions of the table |  | right-click a table or view |
| Delete all rows… | Empty the table and keep its structure |  | right-click a table or view |
| Add row | Add a row at the end |  | table page: buttons, … or right-click a cell |
| Duplicate row | Copy the current row to the end |  | table page: buttons, … or right-click a cell |
| Delete rows | Delete the selected rows when you save |  | table page: buttons, … or right-click a cell |
| Set to null | Remove the selected values |  | table page: buttons, … or right-click a cell |
| Set to default | Let the database fill the selected cells |  | table page: buttons, … or right-click a cell |
| Fill down | Copy the first selected row into the rows below it |  | table page: buttons, … or right-click a cell |
| Paste cells | Write copied cells from a spreadsheet, starting at the current cell |  | table page: buttons, … or right-click a cell |
| Discard changes of these rows | Return the selected rows to their stored values |  | table page: buttons, … or right-click a cell |
| Save changes | Store every change in one transaction |  | table page: buttons, … or right-click a cell |
| Discard changes | Drop every change that is not saved |  | table page: buttons, … or right-click a cell |
| Preview SQL of changes | Show the statements that store the changes |  | table page: buttons, … or right-click a cell |
| Undo edit | Take the last edit back |  | table page: buttons, … or right-click a cell |
| Redo edit | Repeat the edit that was taken back |  | table page: buttons, … or right-click a cell |
| Undo last saved change | Return the rows of the last saved change to their earlier values |  | Database |
| Undo history… | List the saved changes and take any of them back |  | Database |

## Analysis

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Test a value… | Ask the Bloom filters of this Parquet file which row groups cannot contain a value |  | command search |
| Compare versions… | Find the rows that differ between two versions of this table |  | right-click a table or view |
| Show diagram | Draw the tables and the relations between them |  | Database, right-click an attached database, right-click a schema, right-click a table or view |
| What uses this? | List the views, relations and functions that need this entry |  | right-click a table or view, right-click a column, right-click a function, right-click a key, index or other object |
| Explain the query | Show how the source answers the query at the cursor, with warnings and advice | Ctrl+Shift+X | Tools, right-click a tab |
| Explain live reads | Show how SQLite answers the query that repeats while an application watches this table |  | right-click a table or view |
| Dashboard | Open the live dashboard with numbers, charts and tables from your queries | Ctrl+Shift+B | Tools |
| Add to dashboard… | Show the rows of this page as a live tile on a dashboard |  | Tools, right-click a tab |
| Add row count to dashboard… | Watch the number of rows of this table on a dashboard |  | right-click a table or view |

## Design

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Change… | Change the definition |  | right-click a schema, right-click a table or view, right-click a column, right-click a function, right-click a key, index or other object |
| New table like this… | Start with the columns, keys and indexes of this table |  | right-click a table or view |
| New index… | Find and sort rows faster by some columns |  | right-click a folder, right-click a table or view, right-click a column |
| New trigger… | Run statements whenever rows of this table change |  | right-click a folder, right-click a table or view |
| Compare structure with… | Find what differs from another table, schema or database, and write a script that makes them equal |  | Database, Tools, right-click an attached database, right-click a schema, right-click a table or view |
| Word search index… | Index the words in text columns, or delete that index |  | right-click a table or view |

## Import and export

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Save as another format… | Write the rows to a Parquet, CSV, Excel, JSON or other file |  | command search |
| Import data… | Store files or pasted text in a new or existing table | Ctrl+Shift+I | Database, right-click an attached database, right-click a schema, right-click a table or view |
| Script as SQL… | Write the statements that create a database, schema or table again, for this or another product |  | Database, right-click an attached database, right-click a schema, right-click a table or view |
| Describe tables… | Write a data dictionary as a web page or Markdown |  | Database, right-click an attached database, right-click a schema, right-click a table or view |
| Export rows… | Save rows as CSV, Excel, JSON, Parquet, SQL or another format | Ctrl+Shift+E | right-click a tab, right-click a table or view |
| Export several tables… | Save tables as files in a folder, as the sheets of a workbook or as one SQL script |  | Database, right-click an attached database, right-click a schema |
| Copy to… | Store the rows in a table of any open source |  | right-click a tab, right-click a table or view |
| Copy tables to… | Copy several tables or the whole database to another source, with their keys and indexes |  | Database, right-click an attached database, right-click a schema |
| Copy tables from another source… | Choose another open source and copy its tables |  | Database |
| Compare data… | Find and remove the differences between two tables, queries, files, backups or versions |  | Tools, right-click a tab, right-click a table or view |
| Export database as a folder… | Write one text file for each table and the definitions that recreate the database |  | Database |
| Import database folder… | Read a folder that an export of a ReactiveDB database wrote |  | Open, Database |
| Publish a file to the web… | Upload a file, such as a finished export, to a web server or S3 storage |  | Tools |
| Show the latest exported files | Open their folder or copy their paths |  | command search |

## Maintenance

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Save the in-memory database to a file… | Keep the tables of a database that exists only in memory |  | Database |
| Back up… | Write a consistent copy while the database stays in use |  | Database |
| Restore a backup… | Write a ReactiveDB backup to a new database file and open it |  | Tools |
| Prepare a backup command… | Write the command line for the backup tool of this server |  | Database |
| Check a closed database for damage… | Read every part of a database file or backup that is not open |  | Tools |
| Check for damage… | Read every part of this database and report what was found |  | Database |
| Update statistics | Count the values of every table, so that query plans are based on the present data |  | Database |
| Maintain… | Compact, check or rebuild tables and update statistics |  | Database, right-click a table or view |
| Refresh materialized view… | Run the query of the view again and store its present rows |  | right-click a table or view |
| Merge the change log into the file | A merged database opens faster and needs less space. Earlier versions can no longer be restored |  | Database |
| Copy a report as Markdown | Copy a description of this source with its size, health, tables and indexes |  | Database |
| Convert the file format… | Rewrite the database file in another format |  | command search |
| Share this database… | Let other people and programs run queries and commands that you choose |  | Database |
| Share this with others… | Make this query or table an operation of the shared database |  | right-click a tab, right-click a table or view |
| Stop sharing this database | Close the connections of every client |  | Database |
| Forget how this database is shared… | Delete the shared operations and the list of clients from the settings of this computer |  | Tools |
| Show tables, indexes and space | Sizes of tables and indexes, and indexes that are not needed |  | command search |
| Show activity | Running work, sessions and locks |  | command search |
| Show backups | Backups of a file, which can be checked and restored |  | command search |
| Show earlier versions | Earlier versions and snapshots, which can be opened, compared and restored |  | command search |
| Show database settings | Settings of the database with their meaning |  | command search |
| Show users and rights | Accounts and what they may do |  | command search |

## Names

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Rename… | Change the name and see what uses it |  | right-click a schema, right-click a table or view, right-click a column, right-click a function, right-click a key, index or other object |
| Insert name into the editor | Write the name where the cursor is. You can also drag the entry into the editor |  | right-click a table or view, right-click a column, right-click a function |
| Copy as C# | Copy a record with a typed query, an insert and a subscription to changes |  | right-click a tab, right-click a table or view |
| Copy name | Copy the name as SQL writes it |  | right-click any entry |
| Delete… | See what is lost and what uses it, then delete it |  | right-click a schema, right-click a table or view, right-click a column, right-click a function, right-click a key, index or other object |
| What is an application table? | Explain why the rows of this table cannot be changed here |  | right-click a table or view |

## Pages

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Close page | Close the page and ask about changes that are not saved | Ctrl+W | right-click a tab |
| Close other pages | Keep only this page |  | right-click a tab |
| Close all pages | Close every page and keep the sources open |  | right-click a tab |
| Copy page name | Copy the text of the tab |  | right-click a tab |
| Go to the next page | Show the page to the right, or the first one after the last | Ctrl+Page Down or Ctrl+Tab | command search |
| Go to the previous page | Show the page to the left, or the last one before the first | Ctrl+Page Up or Ctrl+Shift+Tab | command search |
| Move page to the left | Change the order of the tabs | Ctrl+Shift+Page Up | command search |
| Move page to the right | Change the order of the tabs | Ctrl+Shift+Page Down | command search |

## Window

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Show or hide the explorer | Give the page the whole width, or show the explorer on the left again | Ctrl+B | Tools |
| Use the theme of the system | Change between light and dark together with the system |  | buttons at the top right |
| Search tables and columns | Go to the search box of the explorer | Ctrl+P | Tools |
| Use the light theme | Always use dark text on a light background |  | buttons at the top right |
| Use the dark theme | Always use light text on a dark background |  | buttons at the top right |
| Move to the next area | Move between the explorer, the page and its results | F6 | command search |
| Move to the previous area | Move between the results, the page and the explorer | Shift+F6 | command search |

## Settings and help

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Function reference… | Search and explain the functions of the selected source | Shift+F1 | Tools, menu above the editor |
| Check for updates | Check for a new desktop version |  | Tools |
| Search commands | Find any command, table or page by name | Ctrl+Shift+P | command search |
| Show keyboard shortcuts | List every shortcut and what it does | F1 | Tools |
| Settings… | Theme, limits, text sizes and file association | Ctrl+, | Tools |

## Close

| Command | What it does | Shortcut | Where |
| --- | --- | --- | --- |
| Detach a database… | Remove an attached database from this source. Its file stays |  | right-click an attached database |
| Close source | Close the source and its pages |  | Database |
| Remove from list | Take this entry out of the explorer. The files stay as they are |  | right-click a table or view |

## Keys inside lists, tables and editors

| Keys | What they do |
| --- | --- |
| Enter | Open the selected table, or expand an entry |
| Left or Right | Collapse or expand an entry |
| Letters | Go to the entry that starts with them |
| F5 | Run the selection or the whole script |
| Ctrl+Enter | Run the selection or the statement at the cursor |
| Ctrl+Space | Propose names and words |
| Ctrl+Shift+Space | Show the arguments of the function at the cursor |
| Esc | Cancel the running query |
| Ctrl+F or Ctrl+H | Find or replace text, also with regular expressions |
| F3 or Shift+F3 | Find the next or previous place |
| Ctrl+G | Go to a line |
| Ctrl+/ | Comment or uncomment lines |
| Alt+Up or Alt+Down | Move lines |
| Ctrl+D | Duplicate the selection or line |
| Ctrl+Shift+K | Delete lines |
| Ctrl+Plus or Ctrl+Minus | Change the text size of editors |
| Enter or F2 | Edit the current value of a table |
| Delete | Delete the selected rows, or remove the selected values |
| F4 | Open the list or calendar of a value |
| Space | Change a yes or no value |
| Ctrl+Up and Ctrl+Down | Show another row in the form |
| Arrow keys | In a diagram: go to the next table |
| Shift+Arrow keys | In a diagram: move the table |
| Ctrl+Arrow keys | In a diagram: move the view |
| +, -, 0, Home | In a diagram: larger, smaller, original size, whole diagram |
| F2 | Rename the selected entry, where the source allows it |
| Delete | Delete the selected entry, where the source allows it |
| Enter | Move from a tab into its page |
| Delete | Close the selected tab |
| Esc | Close a dialog, or cancel what is running in the page |
