# ReactiveDB.UI

ReactiveDB.UI is a desktop application for ReactiveDB databases and for every source that a ReactiveDB adapter can read. Look at data, ask questions without SQL, write queries, design tables, move data and look after databases, in one window. It is written in C# with Avalonia and `ReactiveUI.Primitives`, contains no XAML, and publishes as a Native AOT executable for Windows, Linux and macOS.

The [user guide](ui-guide/README.md) explains every task step by step. This page is about building, packaging and the way the application works.

## Run it

Run from source with .NET 11:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0
```

Pass databases, data files, folders or `.sql` scripts after `--` to open them:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0 -- telemetry.dbrx
```

A second start with files opens them in the window that is already there. Put `--new-window` before the files to open another window.

Create a distributable package. The version is stored in the executable and in the macOS bundle:

```bash
dotnet run --file scripts/PackageUi.cs -- linux-x64 artifacts/ui 1.0.0
```

Use `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` or `osx-arm64`. Native AOT cannot compile for another operating system, so run the script on the system that you are targeting. The script does not sign packages. The [release workflow](Releases.md#desktop-application) signs the Windows files and a manifest of all archives. macOS packages are not notarized.

On Linux, the SQL Server client needs the ICU library (`libicu`).

## Desktop updates

Stable Native AOT releases for Windows, Linux and macOS on x64 and Arm64 check the [latest public release](https://github.com/ChrisPulman/ReactiveDB/releases/latest) at startup and every 24 hours. The check runs in the background. Locally versioned and prerelease builds and SDK runs do not self-update. The running version comes from the embedded assembly informational version, ignoring build metadata. See [Using updates](ui-guide/getting-started.md#update-the-application).

The client uses the public GitHub releases API with a generic user agent and no account token, cookies or application telemetry. Asset requests reveal the platform package being requested. Redirects stay on HTTPS on GitHub API, release or asset hosts. Missing platform files, incomplete releases, rate limits and offline checks produce no automatic alert. Interrupted downloads start over in the user's local application data directory.

### Release trust

Before parsing the UTF-8 schema 1 manifest, the updater requires a detached SHA-256 CMS signature over its exact bytes. The expected publisher is `CN=Open Source Developer Christopher Mark Pulman, O=Open Source Developer, L=Reading, S=Berkshire, C=GB`. The signer must permit digital signatures and code signing. Its OS-trusted chain must include Certum Code Signing 2021 CA with SHA-256 fingerprint `5AC82CBE9F28351E85D5262293BCFC8BACABEAD1294F248C1DF17F81CE5AC3CE`. A renewed leaf with that identity and authority works. A change of authority or publisher identity needs a reviewed trust update.

A trusted RFC 3161 timestamp must cover the signer's signature. The updater checks the timestamp authority's usage and chain and validates the signing chain at that time, allowing a certificate that expired after signing. The version, runtime identifier, archive name, size and SHA-256 must match the signed entry. The helper repeats verification before switching.

### Installation and recovery

Keep the application in a dedicated user-writable folder. Replacement stages the installation beside the original, preserving extra user files and replacing paths supplied by the release. Extraction rejects links and unsafe paths and limits file count, individual size and total expansion. macOS replaces the whole application bundle. The executable path stays the same for file associations.

The old tree stays available until the new window opens. If a first launch fails before confirmation, the next launch attempts rollback. Where atomic directory exchange is unavailable, including Windows, the switch takes two renames. Power loss between them can leave the launch path absent. With all instances stopped, recover the previous installation from the sibling transaction's `backup` directory if the original folder is missing. Keep the transaction and user data until recovery is verified.

## Sources

| Source | Query | Change rows and tables | Import | Export |
| --- | --- | --- | --- | --- |
| ReactiveDB file (`.dbrx`) or in-memory database | ReactiveDB SQL | Yes | Yes | Yes |
| SQLite | SQLite | Yes | Yes | Yes |
| PostgreSQL, MySQL, MariaDB, SQL Server | SQL of the server | Yes | Yes | Yes |
| Shared ReactiveDB database | Queries and commands that the owner allows | With the commands of the owner | No | Yes |
| CSV, TSV, JSON, JSON Lines, Parquet | ReactiveDB SQL, including joins between files | No | No | Yes |
| Excel, Avro, ORC, Arrow IPC, Delta Lake, Iceberg | ReactiveDB SQL over one table at a time | No | No | Yes |
| Combined sources | ReactiveDB SQL across all of the above | No | No | Yes |

Files on a web server or in S3 storage are downloaded with version checks and then opened as local files. A finished export can be uploaded with a manifest that proves its content.

[Open and combine sources](ui-guide/opening-sources.md) and [Data files](ui-guide/data-files.md) describe the details.

## Memory and speed

- The application itself uses about 200 MB. After some use, this becomes 300 MB.
- A ReactiveDB database is in memory while it is open. Expect four to five times the size of the file for tables with many short rows, and about eight times while it opens and for a few minutes afterwards.
- An import into a ReactiveDB database adds its rows to this memory. A CSV file of 260 MB with three million rows needed 1.5 GB, and 2.4 GB for a moment while the rows were saved.
- Tables of every source load page by page while you scroll. A SQLite database of 650 MB with ten million rows needed almost no memory of its own.
- Results of queries stay in memory up to a limit and then move to temporary files. The [settings](ui-guide/window-and-keyboard.md#settings) have both limits.
- Imports, exports, copies and comparisons stream their rows.
- Every operation runs beside the window, shows its progress at the bottom and can be canceled.
- After large operations and when a source closes, the application returns unused memory to the system. A database that uses more than 1 GB is only made smaller after five minutes without input, because the window stops for a few seconds then.
- The window keeps answering during all of this work, usually within a tenth of a second. It can stop for some seconds when the computer has almost no free memory while a database of several hundred megabytes opens.

## Data on this computer

The application keeps its files in one folder of your user account:

| System | Folder |
| --- | --- |
| Windows | `%APPDATA%\ReactiveDB` |
| Linux | `~/.config/ReactiveDB` |
| macOS | `~/Library/Application Support/ReactiveDB` |

It contains the settings, recent sources, saved connections, queries and questions, dashboards, the query history and the open editors. Passwords are never in these files. When you choose to keep one, the Credential Manager of Windows, the Keychain of macOS or the Secret Service of Linux stores it. The application sends nothing to anybody except the servers that you connect to.

## File association

At startup, the application registers itself as the default for `.dbrx` files. Registration affects only your user account and is repeated only when the executable has moved. Clear the option in the settings to remove it.

- **Windows:** the registration is stored under `HKEY_CURRENT_USER`. If you have already chosen another application for `.dbrx`, Windows keeps that choice. Change it in **Settings > Apps > Default apps**.
- **Linux:** a desktop entry, a MIME type and icons are installed under `~/.local/share`.
- **macOS:** the application must run from its `.app` bundle.

## Limits

- The desktop systems have the full feature set. There are no mobile or browser builds.
- SQL Server's client library reports trimming and dynamic-code warnings when it is compiled with Native AOT. They concern CLR types, Microsoft Entra authentication extensions and configurable retry logic. The native application was tried with SQL Server 2022 on Linux: connecting, browsing, editing, queries, plans, import, export, table design and administration work.
- Values of the SQL Server types `geography` and `geometry` are shown and typed as text, such as `POINT (2.25 48.5)`. Rare shapes made of composed curves are shown as bytes.
- A value in a SQL Server column of type `sql_variant` keeps its type when you change it. A new value becomes a number, a date, true or false, a UUID, bytes after `0x`, or text, as it looks.
- Microsoft Entra sign-in is not included. Use a SQL Server login or a Windows account. [Connect to SQL Server](ui-guide/opening-sources.md#connect-to-sql-server) explains named instances, LocalDB, certificates and what was not tried.
