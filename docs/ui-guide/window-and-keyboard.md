# Window and keyboard

This chapter explains the parts of the window, how to reach everything with the keyboard, and what you can set. Every command with its shortcut is in the [list of all commands](commands.md).

## The parts of the window

![The bar at the top, the explorer at the left and the open pages](images/window.png)

- **The bar at the top** has the menus and the search for commands.
- **The explorer** on the left lists every open source with its tables, views, columns, indexes and other objects.
- **Pages** fill the rest. Each table, query, question, diagram or dashboard has a tab. The gray name on a tab is its source.
- **The line at the bottom** appears when there is something to say, such as the progress of a long operation.

Drag the line between two areas to change their sizes. Press <kbd>Ctrl</kbd>+<kbd>B</kbd> to hide the explorer and give a page the whole width.

## The bar at the top

| Control | What it is for |
| --- | --- |
| **New** | Create a table, view, function or database. |
| **Open** | Open a database, data file, folder or saved connection. Recent sources are in the lower part. |
| **Connect…** | Connect to a server or a database link. |
| **New query** | Open an editor for the selected source. |
| **Database** | Everything that you can do with the selected source. Its name is at the top of the menu. |
| **Tools** | Dashboards, comparisons, backups to restore, help and settings. |
| **Search commands** | Find a command, table or page by name. |
| The buttons at the right | Show or hide the explorer, follow the theme of the system, use the light or dark theme, open the settings. |

In a narrow window, some of these move into the **…** menu at the right.

Commands that do not suit the selected source are left out. For example, a CSV file has no **Back up…**.

## Find a command

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, and type a few letters of what you want to do. The list also contains tables, columns and open pages. Press <kbd>Enter</kbd> to use the first entry.

A right-click shows the commands of one thing: a source, a table, a column, a tab or a cell. With the keyboard, press <kbd>Shift</kbd>+<kbd>F10</kbd> or the menu key.

## Use the explorer

- Type in the box above the list to find a table or column in all open sources. <kbd>Ctrl</kbd>+<kbd>P</kbd> moves the keyboard there.
- Double-click a table to open it, or press <kbd>Enter</kbd>.
- Select the arrow beside a table to see its columns and their types. Keys, indexes and other objects are below them.
- Drag a table or column into an editor to insert its name.
- Press <kbd>F2</kbd> to rename the selected entry, and <kbd>Delete</kbd> to delete it. The application shows what would be lost before it deletes anything.

Another program may change the tables of a source. Press <kbd>F5</kbd> in the explorer to read them again.

## Use pages

| To do this | Do this |
| --- | --- |
| Go to the next or previous page | Press <kbd>Ctrl</kbd>+<kbd>Page Down</kbd> or <kbd>Ctrl</kbd>+<kbd>Page Up</kbd>. |
| Close a page | Select the cross on its tab, or press <kbd>Ctrl</kbd>+<kbd>W</kbd>. |
| Close several pages | Right-click a tab, and select **Close other pages** or **Close all pages**. |
| Change the order | Drag the tab, or press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Page Up</kbd> or <kbd>Page Down</kbd>. |

A dot on a tab means that the page has something you have not saved. The application asks before it closes such a page.

## Work without a mouse

Everything works with the keyboard, and screen readers can read the controls.

| Keys | What happens |
| --- | --- |
| <kbd>F6</kbd>, <kbd>Shift</kbd>+<kbd>F6</kbd> | Go to the next or previous area: explorer, page, results. |
| <kbd>Tab</kbd>, <kbd>Shift</kbd>+<kbd>Tab</kbd> | Go to the next or previous control. |
| <kbd>Esc</kbd> | Close a dialog, or stop what is running in the page. |
| <kbd>F1</kbd> | Show all shortcuts. |

On macOS, use <kbd>Command</kbd> in place of <kbd>Ctrl</kbd> and <kbd>Option</kbd> in place of <kbd>Alt</kbd>. The system itself uses <kbd>Command</kbd> with <kbd>Space</kbd>, <kbd>Tab</kbd>, <kbd>H</kbd> and <kbd>Shift</kbd>+<kbd>Q</kbd>, so these shortcuts stay on <kbd>Ctrl</kbd>. The key that a Mac calls <kbd>Delete</kbd> also works where this guide says <kbd>Delete</kbd>.

## Messages and long operations

The result of an operation is shown at the bottom. A message about a success disappears after a while. An error stays until you close it with the cross, and you can copy its text.

Work that takes longer, such as an import or a backup, shows its progress and **Cancel** there. You can continue to work in the meantime, also in the same database. When several operations run, select the line to see all of them.

When a question or form of such work appears while you do something else, it does not take the keys that you are typing. Press <kbd>Tab</kbd> or use the mouse to answer it. A page that opens at such a moment gets a tab, but the page in which you work stays in front. The line at the bottom then says that the new page is open.

When you close the window during such work, one question names everything that would be lost and what happens to it. Work that only reads for the display, such as counting rows, stops without a question. A source stays open while its rows are copied or exported.

## Change the theme

Select one of the three theme buttons at the top right. The first one follows your system, the second one is light, and the third one is dark. The window changes at once, and the choice is remembered.

![The same window in the dark theme](images/dark.png)

## Settings

Select the gear at the top right, or press <kbd>Ctrl</kbd>+<kbd>,</kbd>. On macOS, **Settings…** is also in the menu **ReactiveDB** at the top of the screen.

![The settings window](images/settings.png)

| Setting | What it does |
| --- | --- |
| **Theme** | Same as the buttons at the top right. |
| **Text size of editors**, **Text size of results** | Larger numbers make the text larger. In an editor, you can also press <kbd>Ctrl</kbd>+<kbd>Plus</kbd> and <kbd>Ctrl</kbd>+<kbd>Minus</kbd>. |
| **Rows fetched by a new query** | How many rows a query reads before it stops. You can change it for each query. Exports always contain every row. |
| **Ask before statements that remove or overwrite many rows** | Asks before a query runs that deletes all rows of a table, for example. |
| **Show unsaved editors again when their source is opened** | Keeps the text of editors that you did not save to a file. |
| **Memory for results (MB)** | How much memory the rows of all open results may use together. Further rows are kept in temporary files. |
| **Temporary disk space for results (MB)** | How large these files may become. They are deleted when you close the result. |
| **Open .dbrx files with this application** | See the next section. |

The settings are in `ReactiveDB/settings.json` in your user profile: under `%APPDATA%` on Windows, `~/Library/Application Support` on macOS and `~/.config` on Linux. The passwords of your connections are not in it. The text of unsaved editors is, so that they come back at the next start. On Linux and macOS, only your own user account can read the files in this folder. Several windows can use the same settings at the same time, and a window shows the changes of another one after its next start. To start with the original settings, close the application and delete the file.

## Open `.dbrx` files with a double-click

The application registers itself as a program for `.dbrx` files when it starts. This applies to your user account only. On Windows, the effective default handler can still be controlled by Windows **Default apps** settings, especially if you chose another program before. To turn off ReactiveDB's registration, clear **Open .dbrx files with this application** in the settings.

- **Windows:** If you chose another program for these files before, Windows keeps it. Change it in the Windows settings under **Apps** > **Default apps**.
- **macOS:** This works when the application runs as **ReactiveDB.app**. Move it to the **Applications** folder.
- **Linux:** The application is added to the applications of your desktop. If you do not see it, sign out and sign in again.

Start the program itself to use this, not `dotnet run`.

## How much memory the application uses

The application itself uses about 200 MB, and 300 MB after some use. Open sources and results add to this:

- A ReactiveDB database is held in memory while it is open, and needs about four to five times the size of its file. The memory is given back when you close the source.
- An import into a ReactiveDB database needs memory for all of its rows: about six times the size of a CSV file, and up to nine times while they are saved. To look at a large file without this, open it as a source.
- SQLite databases, servers and data files are read as you scroll. Even a file of 650 MB with ten million rows adds almost nothing.
- Results stay below the limit in the settings, however many rows they have.

While a large database opens, and for a while afterwards, the application needs about eight times the size of the file. It gives back what it no longer needs when you leave the window alone: after 30 seconds, or after five minutes if it uses more than 1 GB. If it uses more than 4 GB, it keeps this memory until you close the source.

If the computer has almost no free memory left, the window can stop for some seconds while a database of several hundred megabytes opens.
