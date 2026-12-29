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

Use `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` or `osx-arm64`. Native AOT cannot compile for another operating system, so run the script on the system that you are targeting. The script does not sign packages. The [release workflow](Releases.md#desktop-application) signs the Windows files and a manifest of all archives. macOS packages are notarized only when [Apple signing](Releases.md#macos-signing) is switched on.

On Linux, the SQL Server client needs the ICU library (`libicu`).

## Install on Windows

Download `ReactiveDB.UI-<version>-win-x64.msi`, or `-win-arm64.msi` for an Arm processor, from the [releases](https://github.com/ChrisPulman/ReactiveDB/releases) and open it. The installer needs no administrator. It copies the application to `%LocalAppData%\Programs\ReactiveDB` for your account and adds an entry to the start menu. For an installation without a window, run `msiexec /i <file> /qn`.

The ZIP archive has the same files. Use it if you want to choose the folder yourself. Linux and macOS have only archives.

- **Update:** the installed application [updates itself](#desktop-updates) like a copy from an archive. You can also open a newer installer. It closes the application, but not while it asks about unsaved work. In that case Windows can ask for a restart. An installer replaces all program files, also those of a newer version that the application has installed itself. Afterwards the application removes files that only its own updates had added. If one of them is in use, the next start repeats this.
- **Older version:** the installer refuses to replace a newer package. Uninstall that first.
- **Remove:** choose **ReactiveDB** in **Settings > Apps > Installed apps**. This also removes the file association, files that updates have added, and temporary data. Your databases, settings and queries stay, and so do saved passwords. The settings and queries are in `%APPDATA%\ReactiveDB`, which you can delete yourself.

If you use the ZIP archive as well, both copies have the same settings. The copy that you started last opens `.dbrx` files.

## Desktop updates

By default, stable Native AOT builds for Windows, Linux and macOS on x64 and Arm64 check the [latest public release](https://github.com/ChrisPulman/ReactiveDB/releases/latest) at startup and every 24 hours. This includes local packages with a stable version above `0.0.0`. Prereleases and SDK runs do not self-update. The updater reads the assembly informational version and ignores build metadata. See [Using updates](ui-guide/getting-started.md#update-the-application).

The client uses the public GitHub releases API with a generic user agent and no account token, cookies or application telemetry. Asset requests reveal the platform package being requested. Redirects stay on HTTPS on GitHub API, release or asset hosts. Missing platform files, incomplete releases, rate limits and offline checks produce no automatic alert. Interrupted downloads start over in the user's local application data directory.

### Release trust

Before parsing the UTF-8 schema 1 manifest, the updater requires a detached SHA-256 CMS signature over its exact bytes. The expected publisher is `CN=Open Source Developer Christopher Mark Pulman, O=Open Source Developer, L=Reading, S=Berkshire, C=GB`. The signer must permit digital signatures and code signing. Its chain must include Certum Code Signing 2021 CA with SHA-256 fingerprint `5AC82CBE9F28351E85D5262293BCFC8BACABEAD1294F248C1DF17F81CE5AC3CE`. A renewed leaf with that identity and authority works. A change of authority or publisher identity needs a reviewed trust update.

Both chains use `CustomRootTrust` on every platform. The application checks the following embedded DER certificates against their SHA-256 fingerprints. The files come from [Certum's root repository](https://www.certum.eu/en/cert_expertise_root_certificates/). Both fingerprints were checked independently against the .NET SDK's `trustedroots/codesignctl.pem`, and the first against `trustedroots/timestampctl.pem` as well. The publisher and time.certum.pl chains in the [alpha.5 package](https://github.com/ChrisPulman/ReactiveDB/releases/tag/v0.0.1-alpha.5) served as examples only.

| Root | SHA-256 |
| --- | --- |
| [Certum Trusted Network CA](https://repository.certum.pl/ctnca.cer) | `5C58468D55F58E497E743982D2B50010B6D165374ACF83A7D4A32DB768C4408E` |
| [Certum Trusted Network CA 2](https://repository.certum.pl/ctnca2.cer) | `B676F2EDDAE8775CD36CB0F63CD1D4603961F49E6265BA013A2F0307B6D0B804` |

A trusted RFC 3161 timestamp must cover the signer's signature. The updater checks the timestamp authority's usage and chain and validates the signing chain at that time, allowing a certificate that expired after signing. The version, runtime identifier, archive name, size and SHA-256 must match the signed entry. The helper repeats verification before switching.

The platform chain engine checks online revocation for each non-root certificate at the authenticated signing time. A revoked certificate fails verification. Unknown or offline revocation status also prevents installation. The next scheduled or manual check tries again. Scheduled failures stay silent. **Check for updates** shows the reason, including failures recorded by the installation helper.

### Installation and recovery

Keep the application in a dedicated user-writable folder. Replacement stages the installation beside the original. Extraction rejects links and unsafe paths and limits file count, individual size and total expansion. The executable path stays the same for file associations.

**macOS** requires a volume that supports atomic directory exchange. The updater switches the entire extracted `ReactiveDB.app`, including the stapled ticket at `Contents/CodeResources` and the signature under `Contents/_CodeSignature`. It never overlays the old tree. The inventory is a sibling named `ReactiveDB.app.reactivedb-files`. Snapshots in the sibling transaction directory identify the original and incoming trees during recovery. No inventory or launch token goes into the app, even before its first launch.

Keep personal files outside the bundle. On the first update there is no reliable inventory, so confirmation saves the entire previous tree as `ReactiveDB.app.saved-<unique id>` beside the app. Subsequent updates save the displaced tree if it differs from the last confirmed inventory. Rollback also saves a new tree changed during first launch. The desktop reports the saved location. Recover any personal files there before removing that folder. If the volume cannot exchange bundles, move the app to a supported writable volume or install the release manually.

**Windows and Linux** retain extra files in the installation. Linux uses atomic directory exchange where supported. Windows and the portable fallback stage files on the installation volume. The helper flushes each staged file and backup, then publishes a flushed journal containing the relative path and old and new SHA-256 values for every change. A dash denotes absence. Each replacement uses a single same-volume rename over the destination, with the main executable last. The executable stays at its original path.

On Windows and Linux the `.reactivedb-files` inventory identifies files supplied by a previous update. Only unchanged inventoried files omitted from the next release are removed. On the first update there is no inventory, so incoming paths replace matching paths and unmatched files remain. Once an inventory exists, the helper refuses to overwrite a locally changed file or a user file that conflicts with a new release path.

Before starting Avalonia or loading its native dependencies, startup takes the installation gate and checks the transaction. A partial switch rolls back. A complete switch gets one launch to open the window and confirm. If that launch exits before confirmation, the next start restores the previous release. A separate helper can replace the Windows executable once the running image exits. Recovery checks file hashes before replaying changes and stops on unexpected contents. Confirmation persists a commit marker before deleting backups. Leave the sibling transaction directory in place during recovery.

A copy from the Windows installer does not update itself while Windows Installer changes any program. The helper waits for up to five minutes and then reports that Windows is busy. A copy from the ZIP archive does not wait. After an installation, startup and the helper first finish the [cleanup](Releases.md#windows-installers) that the application could not do at that time, under the same gate. Until then, they do not recover an older transaction, because that would put older files over those of the installer.

The [Windows desktop proof](../tests/ReactiveDB.UI.DesktopProof/README.md) uses an isolated Native AOT build, a loopback release server and synthetic certificates. The release application has no fixture endpoint or test root.

### SQLite on Linux

The desktop references [SQLite 3.55.0](https://www.nuget.org/packages/SQLite/3.55.0) directly to select the native library used by `Microsoft.Data.Sqlite` through `SQLitePCLRaw.bundle_e_sqlite3`. On both Linux x64 and Arm64 the highest glibc symbol version required by `libe_sqlite3.so` is 2.28 in this package and 2.34 in 3.53.4. Check both ELF version requirements when upgrading. The `ReactiveDB.Sqlite` library takes a caller-supplied provider. Applications using the same provider and supporting glibc 2.28 should select the compatible native package in their executable project.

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

- **Windows:** the registration is stored under `HKEY_CURRENT_USER`. The installer leaves it to the application, and uninstalling removes it. If you have already chosen another application for `.dbrx`, Windows keeps that choice. Change it in **Settings > Apps > Default apps**.
- **Linux:** a desktop entry, a MIME type and icons are installed under `~/.local/share`.
- **macOS:** the application must run from its `.app` bundle.

## Limits

- The desktop systems have the full feature set. There are no mobile or browser builds.
- SQL Server's client library reports trimming and dynamic-code warnings when it is compiled with Native AOT. They concern CLR types, Microsoft Entra authentication extensions and configurable retry logic. The native application was tried with SQL Server 2022 on Linux: connecting, browsing, editing, queries, plans, import, export, table design and administration work.
- Values of the SQL Server types `geography` and `geometry` are shown and typed as text, such as `POINT (2.25 48.5)`. Rare shapes made of composed curves are shown as bytes.
- A value in a SQL Server column of type `sql_variant` keeps its type when you change it. A new value becomes a number, a date, true or false, a UUID, bytes after `0x`, or text, as it looks.
- Microsoft Entra sign-in is not included. Use a SQL Server login or a Windows account. [Connect to SQL Server](ui-guide/opening-sources.md#connect-to-sql-server) explains named instances, LocalDB, certificates and what was not tried.
