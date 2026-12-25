# Look after a database

These tasks are for ReactiveDB files (`.dbrx`). Find them in the **Database** menu for the selected source, or right-click the source in the explorer.

![The Database menu](images/database-menu.png)

## Back up a database

1. Select the database in the explorer.
2. Select **Database** > **Back up…**.
3. Choose a folder and a name. The suggestion is the name of the database with `-backup`.

The backup is a complete database at one point in time. You can keep working while it is written. The message at the bottom names the file when it is complete.

To restore it, close the original database and open the backup, or copy the backup to the place of the original.

Copying a `.dbrx` file yourself while it is open can miss recent changes, because they can still be in the change log beside it. Use **Back up…** instead.

## Merge the change log

Changes are first written to a change log, a folder beside the database that ends in `.wal`. ReactiveDB merges it into the `.dbrx` file from time to time.

Select **Database** > **Merge the change log into the file** to do this now, for example before you copy the database to another computer. When you move a database, always move its `.wal` folder as well if there is one.

## Check a database

The check reads the complete file and looks for damage.

1. Close the database if it is open. Right-click it and select **Close** with its name.
2. Select **Database** > **Check the integrity of a closed database…**.
3. Choose the file.

The message at the bottom says that the file has no integrity errors, or describes the first problem. Restore a [backup](#back-up-a-database) if the file is damaged.

## Refresh the explorer

Select **Database** > **Refresh** to read the list of tables again. Use it when another program changed a server or a SQLite file.

## Look after other databases

For SQLite and servers, run the maintenance statements of that database in an editor, such as `VACUUM;` in SQLite. The commands for backups and the change log appear only for `.dbrx` files.
