# Look after a database

Check the health and size of a database, back it up, go back to an earlier version, and keep it fast. On a server, you can also see who is connected and decide who may do what.

The examples use the sample database. Select **Try sample data** on the start page to open it.

You find the commands of a source in three places:

- Select the source in the explorer, and open the **Database** menu.
- Right-click the source in the explorer.
- Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, type a part of the name, and press <kbd>Enter</kbd>.

Long menus have submenus. Most commands of this chapter are in the submenu **Maintenance**.

## See the state of a database

1. Select the source in the explorer, for example **sample shop 1**.
2. Select **Database** > **Overview**.

The page shows:

| Part | Contents |
| --- | --- |
| **Health** | Problems and advice. The button beside an entry solves the problem or shows more about it. |
| **Size** or **Storage** | Size of the file and of its change log, or unused space. |
| **Server** or **Contents** | Numbers of tables, rows, indexes, and views. On a server, its version, the connections, and whether your connection is encrypted. |
| **Databases** | The databases of a server. |
| **Largest tables** | The largest tables. Select a name to open the table. **Show all** opens the complete list. |

A ReactiveDB file can hold at most 2 GiB. **Used of the 2 GiB limit** shows how close it is, and **Health** warns you in good time. ReactiveDB keeps the whole database in memory, so watch **Memory of this application** too.

Each part is read separately. When one of them cannot be read, for example because you lack the rights, it shows the reason, and the others stay usable. Select **Refresh** to read all of them again. The buttons beside **Refresh** run the most useful commands, such as **Update statistics**.

![Overview of the sample database with its health, size, contents and largest tables](images/administration-overview.png)

### Open the other sections

The page of a source has more sections beside **Overview**. Select one at the top, or press <kbd>Alt</kbd>+<kbd>2</kbd>, <kbd>Alt</kbd>+<kbd>3</kbd>, and so on. <kbd>Alt</kbd>+<kbd>1</kbd> returns to the overview.

| Section | Command in the search | Contents | Available for |
| --- | --- | --- | --- |
| **Storage** | **Show tables, indexes and space** | Tables, indexes, and databases with their sizes | ReactiveDB, SQLite, and servers |
| **Activity** | **Show activity** | Running work, sessions, and locks | ReactiveDB and servers |
| **Backups** | **Show backups** | Backups of a file | ReactiveDB files and SQLite |
| **Versions** | **Show earlier versions** | Earlier versions and snapshots | ReactiveDB |
| **Settings** | **Show database settings** | Settings with their meaning | ReactiveDB, SQLite, and servers |
| **Users** | **Show users and rights** | Accounts and their rights | Servers |
| **Share** | **Share this database…** | [Who can use the database](sharing.md) from other programs and computers | ReactiveDB |

Data files, such as CSV or Parquet, have only the overview, with the size, format, and time of the last change. A ReactiveDB database link has none of these sections.

### Work with a list

- Choose a list in the drop-down at the left, such as **Tables** or **Indexes**.
- Type in **Filter** to keep only the rows that contain the text.
- Select a row, and then an action above the list. You can also right-click the row, or press <kbd>Shift</kbd>+<kbd>F10</kbd>. **Show all values** in this menu shows the complete row, also the texts that are cut in the list.
- Press <kbd>Enter</kbd> on a row to run its main action, such as **Open table**.
- Press <kbd>F6</kbd> to move between the explorer, the actions, and the list.

Lists that change all the time have a check box such as **Every 5 s**. The list is read again at that interval while you can see it. Clear the check box to stop this. When a list cannot be read again, the rows of the last time stay below the message, and your selected row stays selected.

## Copy a report

1. Select the source in the explorer.
2. Select **Database** > **Maintenance** > **Copy a report as Markdown**, or the same button on the overview.

The clipboard then contains the size, health, tables, and indexes as text. Paste it into a message, a wiki page, or a ticket. The report contains no rows of your tables. It works for every source except a ReactiveDB database link.

## Keep a database that exists only in memory

The sample database and every database from **New in-memory database** are lost when you close them.

1. Select the database in the explorer.
2. Select **Database** > **Maintenance** > **Save the in-memory database to a file…**, or the same button on the overview.
3. Enter a path in **New database file**, or select **Browse…**. The ending `.dbrx` is added when you leave it out.
4. Select **Save**.

The new file opens beside the database in memory. From now on, work in the file: later changes in the database in memory are not written to it. Clear **Open it afterwards** to only write the file.

## Back up a database

1. Select the database in the explorer.
2. Select **Database** > **Back up** with the name of the database.
3. For a ReactiveDB file, choose the **Compression**:

   | Compression | Result |
   | --- | --- |
   | **None** | A database file that can be opened directly. |
   | **gzip** | A smaller file. Every system can unpack it. |
   | **Zstandard** | A file that is smaller still, and faster to write and to read. |

4. Keep the suggested name in **File**, or enter another one. The name contains the date and time, so that backups sort by age.
5. Keep **Check the backup afterwards** selected, and select **Back up**.

The message at the bottom names the file and says that the copy has no errors. You can keep working while the backup is written. Select **Cancel** beside the progress to stop. No partial file remains.

The check of a ReactiveDB backup needs as much memory as opening the database. When your computer has too little free memory, the check is not selected, and the text below it shows the amounts.

A backup never replaces an existing file, and old backups are never deleted automatically. The next backup suggests the same folder.

A backup is not encrypted. Keep it in a place that only the right people can read.

Do not copy a `.dbrx` file yourself while it is open. The copy can miss the latest changes, because they are stored in the change log beside the file.

![Dialog to back up shop.dbrx with the compression gzip](images/administration-back-up.png)

### Manage the backups of a database

1. Select the database, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Show backups**.

The list shows the backups in the folder of the database and in the folder of your last backup.

- **Back up…** writes another one.
- **Restore…** writes the selected backup to a new database file.
- **Check** reads every part of the selected backup and reports what it found.
- **Delete…** deletes the selected backup after a question. This cannot be undone.

## Restore a backup

A restored backup is always a new file. No existing database is replaced.

1. Open the section **Backups** of the database, and select the backup.
2. Select **Restore…**.
3. Keep the suggested name in **New database file**, or enter another one.
4. Select **Restore**.

The restored database opens in the explorer. Compare it with the present one, and keep the one that you need.

When the original database is lost, you can restore a ReactiveDB backup without it:

1. Select **Tools** > **Restore a backup…**.
2. Enter the path in **Backup**, or select **Browse…**. The file can end in `.dbrx`, `.gz`, or `.zst`.
3. Select **Restore**.

A SQLite backup is a complete SQLite file. When the original is lost, open the backup itself.

## Back up a server

A complete backup of a server needs the tool of its maker. This prepares the command for you.

1. Select the server in the explorer.
2. Select **Database** > **Maintenance** > **Prepare a backup command…**.
3. Choose the **Database**.
4. Choose in **Contents** whether you want **Structure and rows** or **Structure only**.
5. On PostgreSQL, choose the **Format**. You can restore single tables from an **Archive**. You can read and change an **SQL script** with a text editor.
6. Enter the name of the **File**, and select **Show command**.
7. Select **Copy the backup command**, and run it in a terminal. It asks for the password.

The same dialog shows the command that restores the backup. Create an empty database for it first, and write its name in the command.

On SQL Server, the server writes the backup to its own disk. The statements open in an editor, so that you can read them before you run them. The first one creates the backup, and the second one checks it. The text below them restores the backup as another database: write the name of the new database in place of the example, remove the signs around the statement, and run it.

## Go back to an earlier version

A ReactiveDB file keeps every commit since the last [merge of the change log](#merge-the-change-log). You can look at the database as it was then, compare it with the present one, and restore it.

1. Select the database file in the explorer.
2. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Show earlier versions**.
3. Select a version in the list **Versions**. The newest one is at the top.
4. Select one of these actions:

   | Action | Result |
   | --- | --- |
   | **Look at this version** | The version opens read-only beside the present database. |
   | **Compare with now** | A list shows which tables differ, and how many rows were added, removed, or changed since then. |
   | **Restore to this version…** | The version is written to a new database file, which opens. |

Your present database stays as it is in all three cases. Each action reads the version into memory beside the present database, so a question or a message appears when the free memory is short. To compare with another version, choose the list **Compare with now**, and then the version beside it. A database that exists only in memory has no versions. Take a snapshot instead.

![List of two versions with the actions to look at, compare and restore the selected one](images/administration-versions.png)

### Keep the present state before a change

A snapshot remembers the database as it is now, for example before you run a large update.

1. Open the section **Versions**, and choose the list **Snapshots**.
2. Select **Take snapshot…**.
3. Enter what you are about to change in **Name**, and select **Take snapshot**.
4. Make your changes.

Select the snapshot, and then an action:

- **Look at it** opens the state read-only.
- **Compare with now** shows what changed since then.
- **Save as…** writes the state to a new database file.
- **Release** removes the snapshot from memory. The database stays as it is.

Snapshots need memory for the rows that changed since then. They are lost when you close the database.

## Merge the change log

ReactiveDB writes changes to a change log first, a folder beside the database that ends in `.wal`. A merge moves them into the `.dbrx` file. The database then opens faster and needs less space.

1. Select the database file in the explorer.
2. Select **Database** > **Maintenance** > **Merge the change log into the file**.
3. Read the question, and select **Merge**.

The message at the bottom says that the change log was merged. The tables and rows stay as they are, but you can no longer open or restore the earlier versions. [Back up the database](#back-up-a-database) first when you may need one of them.

When you move a database to another folder or computer, close it first, and move its `.wal` folder as well.

## Convert the file format

A ReactiveDB file has one of three formats. Maintenance keeps the format until you convert it.

1. Select the database file in the explorer.
2. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Convert the file format…**.
3. Choose the **Format**, and select **Convert**.

[Create a database](opening-sources.md#create-a-database) explains the formats. Choose **Compact** when a version before 0.1.0-alpha.2 must read the file. Version 0.1.0-alpha.2 can also read **Incremental (16 KiB)** in our tests. Check your own data before you rely on it.

Converting also merges the change log, so earlier versions can no longer be restored. To undo the conversion, convert the file back.

## Check a database for damage

1. Select a ReactiveDB file or a SQLite file in the explorer.
2. Select **Database** > **Maintenance** > **Check for damage…**.

A report shows **No errors found** with every table and its number of rows. When there is damage, a message describes the first problem. The check of a SQLite file lists all problems, and also finds rows that refer to missing rows of another table.

To check a ReactiveDB file or backup that is not open, select **Tools** > **Check a closed database for damage…**, and choose the file.

The check changes nothing. When a file is damaged, keep it, and [restore a backup](#restore-a-backup). Without a backup, open the damaged file and [recover an earlier version](opening-sources.md#recover-a-damaged-database). To check the tables of a server, see [Maintain tables](#maintain-tables).

## Find out what uses the space

1. Select the source, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Show tables, indexes and space**.
2. Choose a list:

| List | What it shows | Available for |
| --- | --- | --- |
| **Tables** | Every table with its rows and size. | All |
| **Indexes** | Every index and key with its columns. | All |
| **Superfluous indexes** | Indexes whose work another index already does, with the reason. | All |
| **Unused indexes** | Indexes that no query has read since the server started to count. | PostgreSQL, SQL Server |
| **Column storage** | How each column of one table is stored. | ReactiveDB |
| **Finding rows** | How SQLite finds rows by each column. A column without an index makes it read the whole table. | SQLite |
| **Databases** | The databases of a server, or the attached databases of ReactiveDB. | ReactiveDB and servers |

The numbers of rows are exact for ReactiveDB and SQLite. Servers estimate them. ReactiveDB estimates the size of a table from its first rows. SQLite does not report the size of single tables.

In the list **Tables** of a ReactiveDB database, **Inspect storage** opens the column storage of the selected table.

### Remove an index that is not needed

1. Choose the list **Superfluous indexes**, and select an index.
2. Read the columns **Covered by** and **Reason**.
3. Select **Remove index…**, and then **Remove index**.

The rows stay, and changes to the table become faster. To undo this, [create an index](design.md#add-keys-references-checks-and-indexes) with the same columns again. The list shows them in **Columns**, so note them first.

Keep an index in **Unused indexes** when you need it only at certain times, such as at the end of a year.

### Open another database of a server

1. Choose the list **Databases**, and select a database.
2. Select **Open**.

The database opens as a further source with the same account.

## Update statistics

Databases count their values to choose the fastest way for a query. Update these statistics after large changes.

1. Select a ReactiveDB database, a SQLite file, or a server in the explorer.
2. Select **Database** > **Maintenance** > **Update statistics**.

The message at the bottom says that the statistics are up to date. For one table of a ReactiveDB database, open the list **Tables**, select the table, and select **Update statistics** there. ReactiveDB keeps the statistics until you close the database.

## Maintain tables

This is for SQLite files and servers that you did not open read-only.

1. Select the source in the explorer, and select **Database** > **Maintenance** > **Maintain tables…**. For a single table, right-click the table, and select **Maintain** with its name.
2. Choose the **Work**. The text below explains what it does, and whether others can keep working.
3. Choose a **Table**, or keep **Whole database**.
4. Read the statement in **SQL that will run**, and select **Run**.

| Work | SQLite | PostgreSQL | MySQL and MariaDB | SQL Server |
| --- | --- | --- | --- | --- |
| **Update statistics** | Yes | Yes | Yes | Yes |
| **Rebuild indexes** | Yes | Yes | No | Yes |
| **Check for damage** | See [above](#check-a-database-for-damage) | No | Yes | Yes |
| **Compact the file** | Yes | No | No | No |
| **Merge the write-ahead log** | Yes | No | No | No |
| **Optimize** | Yes | No | No | No |
| **Vacuum** | No | Yes | No | No |
| **Rebuild tables** | No | Yes | No | No |
| **Rebuild and compact** | No | No | Yes | No |
| **Tidy indexes** | No | No | No | Yes |
| **Compact the files** | No | No | No | Yes |

The progress shows how many statements are finished. Select **Cancel** beside it to stop. The finished statements stay in effect. When the database answers, for example after a check, a window shows the answer.

**Compact the files** gives free space of a SQL Server database back to the disk. It mixes up the order of the indexes, so select **Tidy indexes** afterwards. You seldom need it, because new rows use the free space first.

ReactiveDB needs none of this. [Merge its change log](#merge-the-change-log) and [update its statistics](#update-statistics) instead.

### Refresh a materialized view

A materialized view of PostgreSQL keeps the rows of its latest refresh. To bring them up to date:

1. Right-click the view, and select **Refresh materialized view…**.
2. Keep **Others can read the view meanwhile** selected if it is offered. The refresh then takes longer when many rows changed. It is offered when the view has rows and a unique index. Create the index in an editor, for example with `CREATE UNIQUE INDEX ON totals (id);`.
3. Select **Refresh**.

The page of the view shows the new rows. You must own the view. In PostgreSQL 17 and later, the right `MAINTAIN` is enough.

## See what is going on

1. Select the source, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Show activity**.
2. Choose a list:

| List | What it shows | Available for |
| --- | --- | --- |
| **Queries and writes** | Queries, returned rows, and writes to files in each minute of the last hour. | ReactiveDB |
| **Variables** | Values that you set with `SET VARIABLE`. | ReactiveDB |
| **Prepared statements** | Statements that you saved with `PREPARE`. | ReactiveDB |
| **Sessions** | Everybody who is connected, with the present statement and its duration. | Servers |
| **Locks** | Sessions that wait for others, with the session that blocks them. PostgreSQL also lists the locks that sessions hold. | Servers |
| **Slowest statements** | Statements that needed the most time since the server started to count. | Servers |

Without special rights on the server, you see only your own sessions. On SQL Server, the sessions, the locks and the slowest statements need the right `VIEW SERVER STATE`. An administrator gives it with `GRANT VIEW SERVER STATE TO reader` in the database `master`. **Slowest statements** needs the extension `pg_stat_statements` on PostgreSQL, and `performance_schema` on MySQL and MariaDB. A message says so when it is missing.

The slowest statements of PostgreSQL, MySQL and MariaDB have placeholders instead of values. Those of SQL Server can contain values from your tables, so look at them before you send them to somebody.

### Stop a statement or a session

1. Choose the list **Sessions** or **Locks**, and select the session.
2. Select an action, and confirm the question:

   - **Cancel statement…** stops the present statement. The session stays connected. SQL Server does not have this.
   - **End session…** disconnects the session. The program that uses it can report an error.
   - **End blocking session…** disconnects the session that the selected one waits for.

Changes that were not committed are undone.

## Change settings

1. Select the source, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Show database settings**.
2. Type a part of the name or the description in **Filter**.
3. Select a setting to see its complete description below the list.

| Source | What you can change |
| --- | --- |
| ReactiveDB | Every setting in the list. The new value applies to all editors until you close the database. |
| SQLite | The settings that are stored in the file: `journal_mode`, `auto_vacuum`, `page_size`, `user_version`, and `application_id`. The other settings last for one connection, so set them at the start of a script. |
| Servers | Nothing here. Use the statements of your server in an editor. |

To change a setting, select it, and select **Change…**. Enter the new value, read the statement, and select **Change**. On ReactiveDB, **Reset** returns to the default value.

ReactiveDB has these settings:

| Setting | Meaning |
| --- | --- |
| `aggregate_workers` | Most workers that calculate the totals of a whole table together, from 1 to 16. The default is 1. |
| `bignum_max_digits` | Most digits of a `BIGNUM` value. |
| `buffer_max_rows` | Most rows that one step of a query, such as sorting or a window, keeps in memory. A query that needs more stops with an error. |
| `recursive_max_rows`, `recursive_max_bytes`, `recursive_max_iterations` | Limits that stop a recursive query with an error. |
| `schema` | Schema of a new table whose name has no schema. |
| `search_path` | Schemas that are searched for a table without a schema. |
| `working folder` | Folder that queries may read files from. |

### Add extensions

- On ReactiveDB, choose the list **Extensions**, select an extension, and select **Load**. Its functions are available until you close the database.
- On PostgreSQL, choose the list **Extensions**, select an extension, and select **Install…**. It is added for every user of the database.

The list **Engine** shows the version of ReactiveDB. The list **Features** shows the options of SQLite.

## Decide who may do what

This is for PostgreSQL, MySQL, MariaDB, and SQL Server.

Select the server, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and run **Show users and rights**. The list **Users and roles** shows the accounts. The list **Rights** shows what each of them may do.

### Create a user

1. Select **New user…**.
2. Enter the **Name** and the **Password**.
3. On MySQL and MariaDB, enter in **Can sign in from** the computer that the user works on. `%` stands for every computer. On PostgreSQL and SQL Server, choose whether the user **Can create databases** and **Can create other users**.
4. Read the statement, and select **Create user**.

The new user can sign in, but sees no tables yet. Leave the password empty on PostgreSQL and SQL Server to create a group that cannot sign in.

On SQL Server, the form creates a login for the server and a user in the open database. A user has rights in one database only.

### Give rights

1. Select **Give rights…**.
2. Choose the **User**.
3. Choose in **On** a database, a schema, or a table.
4. Choose the **Rights**:

   | Rights | The user can |
   | --- | --- |
   | **Read rows** | Read the rows. |
   | **Read and change rows** | Also add, change, and delete rows. |
   | **Everything** | Also change the structure. |

5. For a schema on PostgreSQL, keep **Also for tables that are created later** selected to include tables that you create in the future.
6. Select **May pass these rights on** only when the user may give the same rights to others.
7. Read the statements, and select **Give rights**.

On PostgreSQL, the rights on a database cover only connecting to it. Choose a schema or a table to let a user read rows. On SQL Server, the rights on a database or a schema include the tables that are created later.

### Take rights away

1. Choose the list **Rights**, and select a row.
2. Select **Take rights away…**.
3. Choose one right, or **All of them**, and select **Take away**.

On PostgreSQL, a user can have several rows. Rows of the kind **New tables in schema** and **New sequences in schema** hold the rights on everything that is created later. Take them away as well when the user must not see new tables.

On SQL Server, the list also shows rights that are refused with `DENY`. Such a refusal wins over rights that a role gives. The same button ends the refusal. A user cannot open a table in the explorer when one of its columns is refused. A query that names the other columns works.

To undo this, give the rights again. To delete a user or change a password, run the statement of your server in an editor.
