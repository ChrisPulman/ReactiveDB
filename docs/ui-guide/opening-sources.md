# Open and create sources

A source is anything that you open: a ReactiveDB database, a SQLite file, a server, a data file or a folder. Several sources can be open at the same time. Each one appears in the explorer on the left.

| Source | How to open it | Change data | Import into it | Export from it | Live results |
| --- | --- | --- | --- | --- | --- |
| ReactiveDB file (`.dbrx`) | **New** or **Open** | Yes | Yes | Yes | Yes |
| ReactiveDB database in memory | **New** | Yes | Yes | Yes | Yes |
| SQLite (`.db`, `.db3`, `.sqlite`, `.sqlite3`) | **New** or **Open** | Yes | Yes | Yes | No |
| PostgreSQL, MySQL, MariaDB, SQL Server | **Connect…** | Yes | Yes | Yes | No |
| ReactiveDB database link | **Connect…** | What the server offers | No | No | No |
| CSV, TSV, JSON, JSON Lines, Parquet | **Open** | No | No | Yes | No |
| Excel, Avro, ORC, Arrow | **Open** | No | No | Yes | No |
| Delta Lake and Iceberg tables | **Open** | No | No | Yes | No |

## Create a database

Select **New**, and choose one of these:

- **ReactiveDB database…** creates a `.dbrx` file. This is the usual choice.
- **In-memory database** creates a database that is discarded when you close it. Use it to try things out.
- **SQLite database…** creates a `.db` file that other SQLite programs can open too.

Choose a folder and a name for the file. The application never replaces an existing database. If the name is taken, it asks you to open that database or to choose another name.

## Open a database or data file

1. Press <kbd>Ctrl</kbd>+<kbd>O</kbd>, or select **Open** > **Database or data file…**.
2. Choose the file.

You can also:

- Drag one or more files or folders from your file manager into the window.
- Double-click a `.dbrx` file in your file manager.
- Pass paths when you start the application, for example `ReactiveDB.UI shop.dbrx sales.csv`.

When the source is a single table, its rows appear at once. A long operation shows its progress at the bottom of the window. Select **Cancel** there to stop it.

These file types open:

| Type | Endings |
| --- | --- |
| ReactiveDB | `.dbrx` |
| SQLite | `.db`, `.db3`, `.sqlite`, `.sqlite3`, and any other file with SQLite content |
| Comma-separated and tab-separated text | `.csv`, `.tsv` |
| JSON, and JSON with one object in each line | `.json`, `.jsonl`, `.ndjson` |
| Parquet | `.parquet` |
| Excel | `.xlsx`, `.xlsm` |
| Avro | `.avro` |
| ORC | `.orc` |
| Arrow | `.arrow`, `.arrows`, `.feather`, `.ipc` |

Each sheet of an Excel workbook appears as its own table.

Only one program at a time can have a `.dbrx` file open. Close it elsewhere if a message says that it is in use.

## Open a folder

Select **Open** > **Folder of data files, Delta Lake or Iceberg table…**, and choose the folder.

- A folder of data files shows every supported file in it as a table. You can [combine them in one query](queries.md#query-files).
- A **Delta Lake** table is the folder that contains `_delta_log`. The latest version opens.
- An **Iceberg** table is the folder that contains `metadata`. The current snapshot opens. To open another version, open its `.metadata.json` file instead.

Delta Lake and Iceberg tables inside the chosen folder appear as well. The tables must be complete and on a local disk.

![A folder of data files](images/folder.png)

## Open a recent source

Select **Open** and choose one of the names in the lower part of the menu. Hold the pointer over a name to see its location. The last 12 sources are kept.

A server opens the **Connect to a server** dialog with everything filled in except the password. Passwords are never saved. In-memory databases and database links are not listed.

## Connect to a server

1. Select **Connect…**.
2. In **Adapter**, choose **PostgreSQL**, **MySQL or MariaDB** or **SQL Server**.
3. Fill in the fields, and select **Connect**.

![The connection dialog](images/connect.png)

| Field | What to enter |
| --- | --- |
| **Host** | The name or address of the server. |
| **Port** | The usual port is filled in: 5432 for PostgreSQL, 3306 for MySQL and MariaDB, 1433 for SQL Server. |
| **Database** | The database to use. Leave it empty for the server's default. |
| **User** | Your sign-in name. For SQL Server, leave it empty to sign in with your Windows account. |
| **Password** | Your password. It is used for this connection only. |
| **Additional connection settings** | Extra settings in the form `Name=Value;Name=Value`, such as `SSL Mode=Require`. |

If the connection fails, the reason appears in the dialog and you can correct the fields. Press <kbd>Esc</kbd> to stop waiting.

For a SQL Server with a self-signed certificate, enter `TrustServerCertificate=True` in **Additional connection settings**. Do this only on a network that you trust, because the server's identity is then not checked.

SQL that you run on a server must use the language of that server.

## Connect to a database link

A database link is a ReactiveDB server that offers a fixed list of operations instead of open SQL access. You need a client certificate from the person who runs it.

1. Select **Connect…**, and choose **ReactiveDB database link** in **Adapter**.
2. Enter the **Host** and **Port**.
3. In **Client certificate (PKCS#12 file)**, enter the path of your certificate, such as `client.pfx`. Enter its password in **Password**.
4. In **Certificate authority**, enter the path of the authority's certificate. Leave it empty if your system already trusts that authority.
5. Clear **Check certificate revocation online** only when the certificate has no revocation service.
6. Select **Connect**.

In the editor, replace the text with the name of an operation, and press <kbd>F5</kbd>. The explorer shows no tables, because a link does not list them. Ask the person who runs the server for the names of the operations.

## Browse tables and columns

The explorer shows each source, its schemas, its tables and views, and their columns with types.

- Select the arrow beside a name, or press <kbd>Right</kbd>, to open it. Press <kbd>Left</kbd> to close it.
- Double-click a table, or select it and press <kbd>Enter</kbd>, to see its rows.
- Right-click a name to see the commands for it.
- Hold the pointer over a source to see its location.

![The explorer with an open table and its menu](images/explorer.png)

The explorer updates when you create, change or remove a table with a script. To see changes that were made elsewhere, right-click the source and select **Refresh**.

## Close a source

Right-click the source and select **Close** with its name. Its query tabs close as well. An in-memory database is discarded.

To close everything, close the window. The application finishes writing before it ends.
