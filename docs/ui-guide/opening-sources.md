# Open and combine sources

Open databases, data files, and servers side by side in one window. You can also use tables from several of them in the same query.

Everything that you open is a source. Its tables appear in the explorer on the left. Right-click a source to see its commands. They are also in the **Database** menu while it is selected. Long menus have submenus: most commands of this chapter are in the submenu **Data sources**. You can also press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and type the name of a command.

| Source | Open it with | Read-only | Attach | Combine | Working folder |
| --- | --- | --- | --- | --- | --- |
| ReactiveDB file (`.dbrx`) | **Open database or data file…** | Yes | Yes | Yes | Yes |
| ReactiveDB database in memory | **New in-memory database** | Yes | Yes | Yes | Yes |
| SQLite file (`.db`, `.db3`, `.sqlite`, `.sqlite3`) | **Open database or data file…** | Yes | No | Yes | No |
| CSV, JSON, Parquet, Excel, Arrow, Avro, and ORC files | **Open database or data file…** | Always | No | Yes | No |
| Folder of data files, Delta Lake table, Iceberg table | **Open folder, Delta Lake or Iceberg table…** | Always | No | Yes | No |
| PostgreSQL, MySQL, MariaDB, SQL Server | **Connect to a server…** | Yes | No | Yes | No |
| ReactiveDB database link | **Connect to a server…** | No | No | No | No |

Files on a web server or in S3 storage are downloaded first, and then opened like other files. See [Open a file from the web](#open-a-file-from-the-web) and [Open files from S3 storage](#open-files-from-s3-storage).

## Open the sample database

1. Select **Try sample data** on the start page. You can also select **New** > **Sample data**.

The source **sample shop 1** appears in the explorer with six tables and two views. It exists only in memory. All examples in this chapter use it.

To remove it, right-click **sample shop 1** and select **Close sample shop 1**. The changes that you made in it are lost.

## Open a database or data file

1. Press <kbd>Ctrl</kbd>+<kbd>O</kbd>, or select **Open** > **Open database or data file…**.
2. Choose the file, and select **Open**.

You can also drop files anywhere in the window. The source appears in the explorer. When it has only one table, the rows appear at once.

While a large file opens, the bar at the bottom shows its size and the elapsed time. Select **Cancel** there to stop.

A ReactiveDB database is read into memory completely. When it needs more memory than your computer has to spare, a question shows the expected amounts. Select **Open anyway** to continue, or **Cancel** to leave the file closed.

To close a source, right-click it and select **Close** with its name. The text of its editors is kept, and returns when you open the source again.

## Open a source that you used before

- Select it below **Recent** on the start page.
- Or select **Open**, and choose it from the lower part of the menu.
- Or press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, type a part of its name, and press <kbd>Enter</kbd>.

For a server, the list also shows the port, the user, and the settings that you changed.

A source that you opened read-only opens read-only again. A server asks for the password again, unless you saved it.

To remove one entry, select **✕** beside it on the start page. To remove all entries, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd> and run **Clear the list of recent sources**. The files stay.

## Open a folder of data files

1. Select **Open** > **Open folder, Delta Lake or Iceberg table…**.
2. Choose the folder.

Every data file in the folder appears as a table. A Delta Lake or Iceberg folder appears as one table.

## Open a file from the web

1. Select **Open** > **Open from the web…**. You can also press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, type `open from the web`, and press <kbd>Enter</kbd>.
2. Enter the **Address of the file**, such as `https://example.com/data/sales.parquet`.
3. Check the folder in **Store in**. The first suggestion is your folder for downloads. Later, it is the folder that you used last.
4. Check the **File name**. It must end with the format, such as `.csv`, `.csv.gz`, `.json`, `.parquet`, `.orc`, `.avro`, `.arrow`, `.xlsx`, or `.dbrx`.
5. Select **Download and open**, or press <kbd>Enter</kbd>.

The bar at the bottom shows how much has arrived. You can continue to work, and start more downloads. When the file is complete, it opens like any other file. It stays in the folder, and it is listed below **Recent**.

To stop a download, select **Cancel** in the bar at the bottom. Nothing remains in the folder. The form then shows the same address again when you open it. Only when the computer or the application ends unexpectedly, a file that ends in `.partial` can stay. You can delete it.

A file that exists is not replaced, unless you select **Replace an existing file with this name**. A database is never replaced.

![The form with the address of a file on the web, the folder for downloads and the name that the file gets](images/open-from-the-web.png)

The address must start with `https`. With `http`, others can read and change a file on its way, so `http` only works for a server on your own computer. Addresses with a user name or password are refused.

For a private file, ask its owner for a presigned address. It has a signature after the question mark that gives access for a limited time. The application does not store or show the signature.

Select **More options** for two rare settings:

- **Largest accepted size in MiB** refuses larger files before anything is downloaded. The value is 10,240 (10 GiB) at first.
- **Address of the manifest** is for a file that was [published with a manifest](moving-data.md#publish-a-file-to-the-web). It opens only when it is complete and nobody has changed it since then.

| Message | What to do |
| --- | --- |
| **The file on the server was changed while it was downloaded** | Start again to get the new version. No part of the old one was kept. |
| **The server refused access** | The file is private or does not exist, or the time of a presigned address is over. Ask for a new address. |
| **The server forwards to another address** | Enter the address in the message, if you trust it. |
| **This is the address of a web page** | Open the page in a browser, and copy the address of the download from there. |
| **… sends this file only as a whole** | The server cannot send a file in parts. Such files can have at most 16 MiB. Download a larger one with a browser. |
| **… does not tell which version of the file it sends** | Parts of two versions could be mixed, so the file is refused. Download it with a browser. |

## Open files from S3 storage

You can choose files of a bucket and open them together. Amazon S3 and other servers with the same interface work, when the bucket allows everyone to list its files.

1. Select **Open** > **Open from S3 storage…**.
2. Enter the **Address of the bucket**, such as `https://my-bucket.s3.eu-central-1.amazonaws.com` or `s3://my-bucket`.
3. Enter a **Folder**, such as `sales/2026`, or leave the field empty for the whole bucket. Folders inside it are included.
4. Enter a **Name pattern**, such as `*.parquet`. The character `*` stands for any text, and `?` for a single character. Upper and lower case letters are different.
5. Select **List files**.
6. Check the files that you want. Press the arrow keys and <kbd>Space</kbd>, or click them. All files are checked at the start when there are at most 100. **Check all** and **Uncheck all** change the files that **Find a file** shows.
7. Check **Store in** and **Name of the new folder**, and select **Download and open**.

The line below the list shows how many files are checked, and their total size. Select **Back** to change the address, folder, or pattern.

The new folder keeps the folders of the bucket. It opens as one source with a table for each file. Files of the same kind can also be read together as one table. Databases among the files open as sources of their own.

![The files of a public bucket with their sizes, all of them checked, and the folder that they are stored in](images/open-from-s3.png)

Characters that a file name cannot have, such as `:`, become `_`. When two names are the same afterward, one of them gets a number.

When some files cannot be downloaded, a question names the reasons. Select **Open the other … files** to keep the complete ones, or **Cancel** to remove them all.

Private buckets need signed addresses, which the application does not create. For a single private file, ask for a presigned address and use [Open from the web](#open-a-file-from-the-web).

The list has at most 10,000 files, and a message above it says when there are more. Enter a folder or a narrower pattern to see the others.

## Open a database without changing it

1. Select **Open** > **Open database read-only…**.
2. Choose a ReactiveDB or SQLite file.

The explorer shows **read-only** beside the name. Statements that change data fail with a message, and rows cannot be edited.

To protect a ReactiveDB database that is already open, right-click it and select **Data sources** > **Refuse changes**. Select **Allow changes** in the same menu to end the protection. Pages of its tables that were open must be opened again before you can edit their rows.

## Create a database

1. Select **New** > **New ReactiveDB database…**.
2. Enter the path in **Database file**, or select **Browse…**. The ending `.dbrx` is added when you leave it out.
3. Choose the **Storage format**:

   | Format | Choose it when |
   | --- | --- |
   | **Compact** | You want the smallest file. This suits most databases. |
   | **Paged (4 KiB)** | You want a checksum for every page of the file. |
   | **Incremental (16 KiB)** | The database is large and changes often. Only changed parts are written. |

4. Select **Create**, or press <kbd>Enter</kbd>.

The empty database appears in the explorer. An existing file is never replaced. Choose another name when the dialog says that the file already exists.

Two other kinds are in the same menu:

- **New SQLite database…** asks for a path and creates a SQLite file.
- **New in-memory database** opens at once. You are asked before it closes, because its tables are then lost.

## Save a copy of a database

This works for ReactiveDB databases, also for the sample database and for databases in memory.

1. Right-click the database, and select **Data sources** > **Save a copy as…**.
2. Enter the path in **New database file**.
3. Select **Open the copy afterwards** if you want to continue in the copy.
4. Select **Save copy**.

A message at the bottom shows the path of the copy. The original stays open and unchanged. You can continue to work while the copy is written.

### When the file of an open database is gone

If somebody deletes, moves or renames the file while the database is open, or its drive is disconnected, a notice above the page says that the file no longer exists. What you see is then lost when the database closes. Select **Save a copy…** in the notice to write it to a new file. The notice disappears when the file is back.

When you save a change before that, a question says the same and offers **Save, then save a copy…**. SQLite stores no changes without the file. There, the question offers a backup of the stored rows, and your changes stay on the page until you enter them in the copy. Save this copy at once: SQLite can read a file that is gone only for a few minutes. Windows does not let anybody delete or rename a SQLite file while it is in use.

## Open a database that another program uses

Only one program can use a ReactiveDB database at a time. When you open one that is in use, a dialog names the choices:

- **Open a private copy** shows the database as it is now. The copy is read-only, has **(copy)** after its name, and is removed when you close it.
- **Try again** opens the database after you closed it in the other program.

Select a choice with the arrow keys, and select **Continue**.

A database can also be in a folder where you may not write, for example on a disc or a shared drive. ReactiveDB writes beside a database while it is open, so a dialog offers **Open a private copy** for it. To change the data, copy the file to another folder and open it there.

## Recover a damaged database

When a ReactiveDB database cannot be read, a dialog offers what you can do. Your files stay as they are, whatever you choose.

1. Select **Check the files** and **Continue** to see how many versions can be read, and which is the newest. Nothing is repaired.
2. Select **Recover an earlier version** and **Continue**.
3. Choose the **Version to recover**. The newest readable version is selected.
4. Enter the path in **New database file**, and select **Recover**.

The recovered database opens from the new file. Changes after the recovered version are not in it.

Choose **Try again** after you replaced the damaged files yourself. When the database file itself is damaged, no version can be read. [Restore a backup](administration.md#restore-a-backup) then.

## Open a database of a .NET application

A .NET application can store its own objects in a ReactiveDB database. The file then does not say which field is different in every row.

1. Open the file. The dialog **Which field identifies a row of** the table appears.
2. Compare the example values, and choose the field. The most likely field has the remark **(suggested)**. Choose **No field identifies a row** when the values repeat in every field.
3. Select **Use this field**.

The table appears in the explorer with the remark **Application table**. You can read, search, export, and copy its rows. Only the application can change them.

The answer is kept for this file. To change it, right-click the database, and select **Choose the identifying fields again…**. To read an explanation, right-click the table, and select **What is an application table?**.

## Use the tables of another ReactiveDB database

Attach a second ReactiveDB database to use its tables in the queries of the first one.

1. Right-click **sample shop 1**, and select **Data sources** > **Attach a database…**.
2. Choose the **Database**. **A database file** opens a file, and the other entries are databases that are already open. This field is missing when no other database is open.
3. Enter the path in **Database file**.
4. Change the **Name in queries** if you want a shorter name.
5. Clear **Refuse changes to the attached database** if queries must be able to change it.
6. Keep **Attach it again when … opens** selected to attach it automatically the next time. This option is available when both databases are files.
7. Select **Attach**.

The attached database appears below the first one. Write its name before the table, for example `SELECT * FROM stock.main.items`.

To attach an empty database instead, select **Data sources** > **Attach a new database…**. Enter a path, or select **Keep it only in memory**, and select **Create and attach**.

To remove it, right-click the attached database and select **Detach** with its name. The file stays. For a database that exists only in memory, you must confirm **Discard**, because its tables are lost.

When the file of an attached database is missing the next time, the first database opens without it, and a dialog shows the missing path. Select **Do not attach again** to forget it, or **Cancel** to try again the next time.

To change the automatic attachment later, right-click the attached database. Select **Attach again when … opens** or **Do not attach again automatically**.

## Copy tables from another source

1. Open both sources.
2. Right-click the source that receives the tables, and select **Import and export** > **Copy tables from another source…**.
3. Choose the source that has the tables. When only one other source is open, it is used at once.
4. Continue in the copy dialog.

## Combine tables from several sources

Combine tables when they are in different kinds of sources, for example a database and a CSV file.

1. Open the sources that you need.
2. Select **Open** > **Combine sources…**.
3. Type a part of a name in **Find a table** to shorten the list.
4. Select the tables. With the keyboard, press <kbd>Tab</kbd> to go to the list, move with the arrow keys, and press <kbd>Space</kbd>.
5. Change the **Name in queries** of the highlighted table if you want another name.
6. Select **Combine**.

A new source such as **combined 1** appears in the explorer with the selected tables.

To try it, save this text as `managers.csv`, and open the file beside the sample database:

```text
store_id,manager
1,Ana
2,Ben
```

Combine `orders` from **sample shop 1** with `managers.csv`. Its name in queries is `managers`. Select **New query** in the menu of **combined 1**, enter this query, and [run it](queries.md#run-a-script):

```sql
SELECT m.manager, count(*) AS orders
FROM orders o
JOIN managers m ON m.store_id = o.store_id
GROUP BY m.manager;
```

The rows stay in their sources. After a query, the message at the bottom shows how many rows were read from each file or server. To see the origin of every table and the rows read from it, right-click the combined source, and select **Overview**.

![Dialog with the tables of two sources, where orders and managers.csv are selected](images/combine-sources.png)

To list the names of all combined tables in a query, use `SHOW TABLES`. `SHOW ALL TABLES` also shows their sources.

To change the selection, right-click the combined source, and select **Choose the combined tables…**. You can also select **Choose tables…** on its **Overview** page. Your open editors stay. A table with the remark **not found in the source** was renamed or removed there. Clear it, and select its successor.

To close it, right-click it and select **Close** with its name. The sources stay open. A combined source is closed when the window closes. When you close one of the sources first, its tables leave the combined source.

### Load a table into memory

Load a file or server table when you query it often.

1. Right-click the table below the combined source, and select **Load into memory…**.
2. Compare the needed memory with the free memory.
3. Select **Load into memory**. When memory is short, the button is named **Load anyway**.

Later changes in the source do not appear in the copy. To use the current rows again, right-click the table, and select **Read from the source again**.

The copy stays in the combined source when you close the file or server that it came from.

### Limits of combined sources

- Combined tables are read-only. Change rows in their own source. A table that you loaded into memory is a copy, and changes to it are lost.
- You can create additional tables in the combined source. They are lost when it closes, and you are asked before that.
- Views, prepared statements, and `MERGE` can use a file or server table only after you loaded it into memory.
- **Live** runs a query again when a ReactiveDB database changes. It does not notice changes in files and on servers.
- A ReactiveDB database link cannot be combined.

## Connect to a server

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>O</kbd>, or select **Connect…**.
2. Choose the **Database type**.
3. Enter the **Server**, **Port**, **User**, and **Password**. The usual port of the database type is filled in.
4. Open the list of **Database** to see the databases of the server, or type a name. PostgreSQL uses the database with the name of the user when it is empty.
5. Select **Test connection** to try the settings. The result shows the version of the server and the time of its answer. While the test runs, **Cancel the test** stops it.
6. Select **Connect**, or press <kbd>Enter</kbd> in a text field.

The server appears in the explorer with its schemas and tables. When the connection fails, the reason appears in the dialog, and you can correct the settings.

![Form with the type, server, port, user, password and database of a connection](images/connect-to-server.png)

Select **Refuse changes** to make the connection read-only.

### Use a connection string

1. Copy a connection string in another program.
2. Select **Paste connection string** in the form.

The form is filled, including the options below. These texts work:

- Connection strings of .NET, such as `Host=db.example.com;Database=shop;Username=reader`
- Addresses, such as `postgresql://reader@db.example.com/shop`, also with `DATABASE_URL=` before them
- JDBC addresses, such as `jdbc:mysql://db.example.com/shop`
- Settings of PostgreSQL programs, such as `host=db.example.com dbname=shop user=reader`
- Connection strings of SQLite, such as `Data Source=C:\data\shop.db`

A message in the form names settings that ReactiveDB does not use. Check the **Password**.

Select **Copy connection string** to copy the settings for another program. The password is not copied.

### Encryption, time limits and other settings

Select **Show encryption, time limits and other settings** to change these options:

| Option | Meaning |
| --- | --- |
| **Encryption** | **Automatic** uses encryption when the server offers it. On SQL Server, it always uses encryption, and the certificate must be trusted. **Encrypted, and the certificate must be trusted** is the safest choice. **Encrypted, but the certificate is not checked** does not prove that you reached the right server. **Not encrypted** lets others on the network read your password and data. |
| **Certificate authority** | Appears when the certificate must be trusted, except for SQL Server. Choose a file with the authority that signed the certificate of the server. Leave it empty to use the authorities that your computer trusts. |
| **Seconds to wait for a connection** | Leave it empty for 15 seconds. |
| **Seconds until a statement is stopped** | Leave it empty to wait until the statement finishes or you cancel it. |
| **Additional settings** | Other names and values from a connection string, separated by semicolons, such as `Keepalive=30`. For SQL Server, an example is `MultiSubnetFailover=True`. |

### Connect to SQL Server

| You want to | Enter |
| --- | --- |
| Use a server on its usual port | **Server** `db.example.com`, and **Port** `1433`. `db.example.com,1500` in **Server** sets another port. |
| Use a named instance | **Server** `db.example.com\SQLEXPRESS`. Leave the **Port** at 1433, because the service **SQL Server Browser** tells the real one. If this service does not run, enter only the computer and the port of the instance. |
| Use LocalDB on Windows | **Server** `(localdb)\MSSQLLocalDB`, and leave **User** empty. LocalDB exists only on Windows. |
| Sign in with your Windows account | Leave **User** empty. On Linux and macOS, this needs a Kerberos ticket. Use a SQL Server login when you have none. |
| Sign in with a SQL Server login | Enter its name in **User**, and its **Password**. The server must allow SQL Server logins besides Windows accounts. |

An empty **Database** opens the default database of your login, which is often `master`.

A SQL Server without a certificate of its own writes one, and no computer trusts it. The connection then fails with a message about the certificate. Choose one of these ways:

- Ask the administrator to install a certificate from an authority that your computer trusts. This is the safe way.
- Under the other settings, set **Encryption** to **Encrypted, but the certificate is not checked**. Do this only for a server on your own computer or in a network that you trust.

SQL Server has no read-only connections. With **Refuse changes**, ReactiveDB reads every statement before it runs, and refuses the ones that can change something. It also refuses `EXEC`, because nobody can see what a procedure does, and `NEXT VALUE FOR`, because it takes a number from a sequence. A login that may only read protects the data better.

These parts were tried with SQL Server 2022 on Linux and a SQL Server login. Other versions, Azure SQL, LocalDB, named instances and a successful sign-in with a Windows account were not tried.

## Open a SQLite file with options

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>O</kbd>, and choose the **Database type** **SQLite file**.
2. Enter the path in **Database file**, or select **Browse…**.
3. Select **Create the file** to create an empty one, or **Refuse changes** to open it read-only.
4. Select **Connect**.

**Test connection** does not create the file. It only checks whether **Connect** can.

## Connect to a database link

A ReactiveDB database link offers operations of a .NET server. It uses a certificate instead of a password.

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>O</kbd>, and choose the **Database type** **ReactiveDB database link**.
2. Enter the **Server** and **Port**.
3. Choose your **Client certificate** (`.pfx` or `.p12`), and enter its **Password**.
4. Choose a **Certificate authority** when the server uses a private one.
5. Keep **Check certificate revocation online** selected, unless your network blocks the check.
6. Select **Connect**.

## Save a connection

1. Select **Save this connection** in the form of **Connect to a server…**, and enter a **Name**. For a server that is already open, right-click it and select **Save this connection…**.
2. Select **Keep the password in …** if you want to connect without entering the password. The password goes to the password store of your operating system. It is never in the settings of ReactiveDB.
3. Select **Connect** or **Save**.

The option for the password is missing, and the form says so, when your computer has no password store that ReactiveDB can use:

| System | Password store |
| --- | --- |
| Windows | Credential Manager |
| macOS | Keychain |
| Linux | The keyring of your desktop. The program `secret-tool` must be installed. |

To use a saved connection, select **Open** > **Connect to** with its name. When the password is missing, the form opens with all other settings.

Every saved connection needs its own name. A message appears when the name is already used. The explorer shows the server under this name.

To change saved connections:

1. Select **Open** > **Saved connections…**.
2. Choose a connection.
3. Select **Edit…**, **Duplicate…**, **Remove**, or **Connect**.

**Remove** deletes only the settings and the stored password on this computer. The server and its data stay.

## Work with an open connection

Right-click the server in the explorer:

- **Reconnect** connects again after the server was restarted or the network failed. Your editors stay.
- **Open another database of this server…** lists the databases of the server, and opens the chosen one as another source.
- **Connect with other settings…** opens the form with the current settings, and opens the result as another source.
- **Save this connection…** keeps the settings under a name.

## Let queries read files

Queries of a ReactiveDB database can read files such as `read_csv('sales.csv')`. For safety, they can use only one folder and the folders in it. This is the folder of the database file at first. A database in memory has none.

1. Right-click the database, and select **Data sources** > **Working folder…**. In the menu of a combined source, **Working folder…** is not in a submenu.
2. Enter the **Folder**, or select **Browse…**. Leave it empty to stop queries from using files.
3. Keep **Use it again when … opens** selected to keep the choice for a database file.
4. Select **Apply**.

A message at the bottom confirms the folder. Use names relative to it in your queries.

## Open files from the file manager

When ReactiveDB is the default handler for `.dbrx` files, double-click a file to open it. If the application is already running, it adds the file as a source in the existing window.

You can also start the application with one or more paths:

```shell
ReactiveDB.UI sales.dbrx managers.csv
```

Add `--new-window` before the paths to open them in a window of their own.

To change what a double-click does, open the settings, and clear **Open .dbrx files with this application**.
