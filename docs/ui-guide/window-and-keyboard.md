# Window and keyboard

This chapter lists every button, menu command and shortcut.

## Bar at the top

| Control | What it does |
| --- | --- |
| **New** > **ReactiveDB database…** | Creates a `.dbrx` file. |
| **New** > **In-memory database** | Creates a database that is discarded when it is closed. |
| **New** > **SQLite database…** | Creates a SQLite file. |
| **Open** > **Database or data file…** | Opens a file. |
| **Open** > **Folder of data files, Delta Lake or Iceberg table…** | Opens a folder. |
| **Open** > recent names | Opens a source that you used before. |
| **Connect…** | Connects to a server or a database link. |
| **New query** | Opens an editor for the selected source. |
| **Database** | Shows the commands of the selected source. |
| Monitor, sun and moon | Follow the system theme, light theme, dark theme. |
| **Settings** | Turns the `.dbrx` file association on or off. |

## Commands of a source

These are in the **Database** menu and in the menu that appears when you right-click a name in the explorer.

| Command | What it does | Available for |
| --- | --- | --- |
| **Query rows** | Opens a tab with the rows of the table. | Tables and views, right-click only |
| **New query** | Opens an editor for this source. | All sources |
| **Refresh** | Reads the list of tables again. | All sources |
| **Import a data file…** | [Creates a table from a file](moving-data.md#import-a-data-file). | ReactiveDB, SQLite and servers |
| **Merge the change log into the file** | [Completes the `.dbrx` file](administration.md#merge-the-change-log). | `.dbrx` files |
| **Back up…** | [Writes a copy of the database](administration.md#back-up-a-database). | `.dbrx` files |
| **Close** with the name | Closes the source and its tabs. | All sources |
| **Check the integrity of a closed database…** | [Looks for damage](administration.md#check-a-database). | `.dbrx` files, **Database** menu only |

## Query tab

| Control | What it does |
| --- | --- |
| **Run** | Runs the selected text or the whole script. |
| **Cancel** | Stops the query. |
| **First 1,000**, **First 10,000**, **First 100,000**, **All rows** | Sets how many rows are shown. |
| **Export…** | [Saves every row to a file](moving-data.md#export-a-result). |
| **Import…** | [Creates a table from a file](moving-data.md#import-a-data-file). |
| **Live** | [Runs the query again after each change](queries.md#keep-a-result-up-to-date). ReactiveDB databases only. |
| Cross on the tab | Closes the tab. |

## Shortcuts

On macOS, use <kbd>Command</kbd> instead of <kbd>Ctrl</kbd>.

| Keys | Where | What happens |
| --- | --- | --- |
| <kbd>F5</kbd> | Anywhere | Runs the current tab. |
| <kbd>Ctrl</kbd>+<kbd>Enter</kbd> | Editor | Runs the current tab. |
| <kbd>Esc</kbd> | Anywhere | Stops the running query, or closes the dialog. |
| <kbd>Ctrl</kbd>+<kbd>O</kbd> | Anywhere | Opens a file. |
| <kbd>Ctrl</kbd>+<kbd>N</kbd> | Anywhere | Opens another editor. |
| <kbd>Ctrl</kbd>+<kbd>W</kbd> | Anywhere | Closes the current tab. |
| <kbd>Tab</kbd>, <kbd>Shift</kbd>+<kbd>Tab</kbd> | Anywhere except the editor | Moves to the next or previous control. |
| <kbd>Right</kbd>, <kbd>Left</kbd> | Explorer | Opens or closes the selected entry. |
| <kbd>Enter</kbd> | Explorer | Shows the rows of a table, or opens or closes another entry. |
| Arrow keys, <kbd>Page Up</kbd>, <kbd>Page Down</kbd> | Results | Move to another cell. Hold <kbd>Shift</kbd> to select. |
| <kbd>Home</kbd>, <kbd>End</kbd> | Results | Moves to the first or last column. |
| <kbd>Ctrl</kbd>+<kbd>Home</kbd>, <kbd>Ctrl</kbd>+<kbd>End</kbd> | Results | Moves to the first or last cell. |
| <kbd>Enter</kbd> | Results | Shows the complete value. |
| <kbd>Ctrl</kbd>+<kbd>A</kbd> | Results | Selects every row. |
| <kbd>Ctrl</kbd>+<kbd>C</kbd> | Results | Copies the selected values. |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> | Results | Copies the selected values with the column names. |

Inside the editor, <kbd>Tab</kbd> inserts a tab character.

## Change the theme

Select one of the three buttons at the top right. The first one follows your system, the second one is light, and the third one is dark. The window changes at once, and the choice is remembered.

![The dark theme](images/dark.png)

## Open `.dbrx` files with a double-click

The application makes itself the default program for `.dbrx` files when it starts. This applies to your user account only. To turn it off:

1. Select **Settings**.
2. Clear **Make this application the default for .dbrx files**.

![The settings dialog](images/settings.png)

The dialog shows whether the change worked. On each system:

- **Windows:** if you chose another program for `.dbrx` files before, Windows keeps it. Change it in the Windows settings under **Apps** > **Default apps**.
- **macOS:** the association works when the application runs as **ReactiveDB.app**. Move it to the **Applications** folder.
- **Linux:** the association is added to your desktop's list of applications. If you do not see it, sign out and sign in again.

Start the program itself, not `dotnet run`, to use the association.

## Messages

The line at the bottom shows the result of the last operation. Errors are red. Select the cross to remove a message.

While a file opens, imports, exports or is backed up, the line shows a progress bar and **Cancel**. One of these operations can run at a time. Queries run independently of them.

## Where settings are stored

The theme, the row limit, the file association and the recent sources are in `ReactiveDB/settings.json` in your user profile: under `%APPDATA%` on Windows, `~/Library/Application Support` on macOS and `~/.config` on Linux. Passwords are not in it. Delete the file while the application is closed to start with the original settings.
