# ReactiveDB.UI

ReactiveDB.UI is a desktop application for creating, querying and maintaining ReactiveDB databases and for working with every ReactiveDB adapter. It is written in C# with Avalonia and `ReactiveUI.Primitives`, contains no XAML, and publishes as a Native AOT executable for Windows, Linux and macOS.

The [user guide](ui-guide/README.md) explains every task step by step.

## Run it

Run from source with .NET 11:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0
```

Pass database or data file paths after `--` to open them:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0 -- telemetry.dbrx
```

Create a distributable package. The version is stored in the executable and in the macOS bundle:

```bash
dotnet run --file scripts/PackageUi.cs -- linux-x64 artifacts/ui 1.0.0
```

Use `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` or `osx-arm64`. Native AOT cannot compile for another operating system, so run the script on the system that you are targeting. Packages are not signed or notarized.

On Linux, the SQL Server client needs the ICU library (`libicu`).

## Open a source

| Source | How to open it | SQL | Import | Export |
| --- | --- | --- | --- | --- |
| ReactiveDB file (`.dbrx`) or in-memory database | **New** or **Open** | Full ReactiveDB SQL | Yes | Yes |
| SQLite | **New** or **Open** | SQLite | Yes | Yes |
| PostgreSQL, MySQL or MariaDB, SQL Server | **Connect** | Server dialect | Yes | Yes |
| Database link | **Connect** | Operations registered by the server | No | No |
| CSV, TSV, JSON, JSON Lines, Parquet | **Open** a file or folder | ReactiveDB SQL, including joins between files | No | Yes |
| Excel, Avro, ORC, Arrow IPC | **Open** a file or folder | ReactiveDB SQL over one source at a time | No | Yes |
| Delta Lake and Iceberg tables | **Open** the table folder | ReactiveDB SQL over one source at a time | No | Yes |

You can also drop files on the window. Recent sources are listed in the **Open** menu. Passwords are never saved.

## Query

- <kbd>F5</kbd> or <kbd>Ctrl</kbd>+<kbd>Enter</kbd> runs the selected text, or the whole script. <kbd>Esc</kbd> cancels.
- Rows appear while the query is still running. The limit next to **Cancel** sets how many rows are kept in memory.
- **Live** runs the query again after each committed change to a ReactiveDB database.
- <kbd>Ctrl</kbd>+<kbd>C</kbd> copies the selected cells for a spreadsheet. <kbd>Enter</kbd> or a double-click shows a complete value.
- **Export** runs the script again without the row limit and streams every row to CSV, JSON, JSON Lines, Excel, Parquet, Arrow or Avro. Only scripts made of queries can be exported.

<kbd>Ctrl</kbd>+<kbd>O</kbd> opens a file, <kbd>Ctrl</kbd>+<kbd>N</kbd> opens another editor and <kbd>Ctrl</kbd>+<kbd>W</kbd> closes it. On macOS, use <kbd>Command</kbd> instead of <kbd>Ctrl</kbd>.

## Import

**Import** creates a table from a data file. Column types are inferred from the first 1,024 rows. If a later row does not fit, the import stops and the new table is removed.

Imports into SQLite and servers use several statements without one enclosing transaction. If the application is terminated during an import, a partly filled table can remain.

## Maintain a database

The **Database** menu and the explorer's context menu can merge the change log into the `.dbrx` file, write a consistent backup while the database is in use, and refresh or close a source. The integrity check needs exclusive access, so close the database before you check it.

## Themes

The three buttons at the top right select the system, light or dark theme. Open windows change at once, and the choice is remembered.

## File association

At startup, the application registers itself as the default for `.dbrx` files. Registration affects only your user account and is repeated only when the executable has moved. Clear the option in **Settings** to remove it.

- **Windows:** the registration is stored under `HKEY_CURRENT_USER`. If you have already chosen another application for `.dbrx`, Windows keeps that choice. Change it in **Settings > Apps > Default apps**.
- **Linux:** a desktop entry, a MIME type and icons are installed under `~/.local/share`.
- **macOS:** the application must run from its `.app` bundle.

## Limits

- The desktop systems have the full feature set. There are no mobile or browser builds.
- SQL Server's client library reports trimming and dynamic-code warnings when it is compiled with Native AOT. They concern CLR types, Microsoft Entra authentication extensions and configurable retry logic. Other SQL Server features work in the native application.
- `geography`, `geometry` and `hierarchyid` columns must be converted in the query, for example `SELECT place.ToString() AS place FROM shops`.
- Microsoft Entra sign-in is not included. Use a SQL Server login. For a server with a self-signed certificate, enter `TrustServerCertificate=True` in **Additional connection settings** only if you trust the network.
