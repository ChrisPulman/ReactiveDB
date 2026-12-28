# SQL integration

The host grants file and external database access explicitly. File readers
are bound for one query. Live database grants and attachments belong to a
connection. These registrations create no persistent catalog entries.

## Managed files under a granted root

Set `FileTransferRoot` on the database, reference the reader's package, and
register its factory under the function name in `FileQueryOptions.Readers`.
Pass those options to `QueryFilesSqlAsync`. Declare every physical column
when registering so it has the same SQL type for empty and populated inputs.
SQL projection happens after the reader binds.

```csharp
using ReactiveDB;

namespace Examples;

public static class ManagedFiles
{
    public static async Task PrintEventsAsync(string inputDirectory, CancellationToken cancellationToken)
    {
        var database = new Database { FileTransferRoot = inputDirectory };
        var columns = new Dictionary<string, string> { ["id"] = "INTEGER" };
        var options = new FileQueryOptions(16 * 1024 * 1024)
        {
            Readers = new Dictionary<string, SqlFileReader>
            {
                ["read_avro"] = AvroFile.CreateSqlReader(columns),
            },
        };

        await foreach (var row in database.QueryFilesSqlAsync(
            "SELECT id FROM read_avro('imports/events.avro') WHERE id > 0",
            options,
            cancellationToken))
        {
            Console.WriteLine(row["id"]);
        }
    }
}
```

| SQL function | Package factory | Input |
| --- | --- | --- |
| `read_xlsx` | `ExcelWorkbook.CreateSqlReader` | Workbook. Select a named sheet in the host factory or use the first sheet. Declare columns in worksheet order. Every row is data and shorter rows are padded with NULL. |
| `read_avro` | `AvroFile.CreateSqlReader` | Avro object container file. |
| `read_orc` | `OrcFile.CreateSqlReader` | ORC file. |
| `iceberg_scan` | `IcebergTable.CreateSqlReader` | Metadata JSON of format version 1, 2 or 3. References below the recorded table location resolve in the directory that now contains the table. Other relative references resolve from the metadata directory. An optional host-supplied snapshot ID selects a snapshot. |
| `delta_scan` | `DeltaLakeSnapshot.CreateSqlReader` | Table directory. The host supplies the commit version. The newest complete checkpoint at or before that version is used. |

Each function accepts one local input as a quoted path or a list containing
one quoted path. SQL reader options, globs and multiple paths in one call
are rejected. Lakehouse metadata and its referenced files stay under the
granted root, including checks on paths that traverse links.
Errors for unavailable format features come from the managed adapters.

Avro and ORC decimals, nanosecond timestamps, durations, maps and unions
become SQL values of the declared type, also in Avro and ORC data files of an
Iceberg table. A decimal with more than 38 digits is an error. An ORC
timestamp without a time zone requires a file with a UTC writer time zone.

### Delta tables

`delta_scan` and `DeltaLakeSnapshot` read reader versions 1 to 3 with the
table features `columnMapping`, `deletionVectors`, `timestampNtz` and
`v2Checkpoint`. The read-only adapter acknowledges `vacuumProtocolCheck`, whose
operational requirements apply to VACUUM implementations. Every other reader
feature is rejected by name. See the [Delta VACUUM Protocol Check specification](https://github.com/delta-io/delta/blob/master/PROTOCOL.md#vacuum-protocol-check).

- Checkpoints: one classic Parquet file, several Parquet parts, or a V2
  checkpoint in JSON or Parquet with sidecars. An incomplete set of parts is
  ignored. A damaged checkpoint is an error. The reader does not go back to an
  older one.
- Deletion vectors: inline and in files with a relative location. The size,
  checksum, row count and position of each vector are checked.
- Column mapping: `name` and `id` mode, also inside nested types. The result
  has only the logical names. `id` mode requires Parquet field identifiers.
- Added columns: `delta_scan` returns NULL for a column of the table schema
  that an older data file does not have. The direct API without column mapping
  returns the columns of each file.

In the direct API, the `LoadAsync` overload with a `listFiles` callback uses
checkpoints. The callback returns the file names in `_delta_log`. The overload
without it replays the JSON log from version 0.

Absolute paths to data files or deletion vectors are not supported.

### Iceberg tables

`iceberg_scan` and `IcebergTable` read format versions 1 to 3. Version 3 adds:

- Deletion vectors in Puffin files. A vector replaces the position delete files
  of its data file. Compressed Puffin footers are not supported.
- Results with the names and types of the selected schema. Columns are matched
  by field identifier, so each data file must contain identifiers. A column that
  a file does not have takes its `initial-default`, its identity partition value
  or NULL. The current snapshot uses the current schema. A snapshot selected by
  its ID uses its own schema.
- The types `unknown`, `variant`, `timestamp_ns` and `timestamptz_ns`.
  `geometry`, `geography` and other types are rejected by name.
- Row lineage. Declare the SQL columns `_row_id` and
  `_last_updated_sequence_number`, or set `IcebergReadOptions` in the direct
  API. Both are NULL when the snapshot was written before the upgrade to
  version 3.

Tables with encryption keys are rejected. Equality deletes require the direct
API with a field mapping callback. Version 1 and 2 tables return the physical
rows of their files.

## HTTP file queries and COPY

Reference `ReactiveDB.Http` and configure a host-owned `HttpSqlFileAccess` on
`Database.RemoteFiles` or `DatabaseFile.RemoteFiles`. For an individual query
the host can also provide `FileQueryOptions.RemoteFiles`.

```csharp
using ReactiveDB;

namespace Examples;

public static class RemoteFiles
{
    public static HttpSqlFileAccess CreateAccess() => new(
        (method, uri) => uri.Scheme == "https" && uri.IdnHost == "files.example.net"
            && uri.IsDefaultPort && uri.AbsolutePath.StartsWith("/exports/", StringComparison.Ordinal)
            && (method == HttpMethod.Get || method == HttpMethod.Put),
        maxBytes: 64L * 1024 * 1024,
        manifest: data => new Uri(data.GetLeftPart(UriPartial.Path) + ".commit"));

    // The caller owns the access object and disposes it after the last statement.
    public static Database Open(HttpSqlFileAccess access, string stagingDirectory) => new()
    {
        FileTransferRoot = stagingDirectory,
        RemoteFiles = access,
    };
}
```

```sql
COPY (SELECT id FROM items) TO 'https://files.example.net/exports/items.csv';
COPY imported_items FROM 'https://files.example.net/exports/items.csv';
SELECT id FROM read_csv('https://files.example.net/exports/items.csv');
```

Use `ExecuteSqlAsync` outside an explicit connection transaction for remote
COPY and `QueryFilesSqlAsync` for the SELECT.
CSV, JSON and Parquet use the existing SQL codecs. Whole-file readers and
Parquet metadata also accept a URL. Use one object per reader call or COPY
statement. Remote GLOB, Hive discovery, append, overwrite, partitioned
publication and remote database-directory export are outside this API.

The host callback approves each outbound GET and PUT, including range reads
and manifest requests. Redirect responses fail without contacting the
redirect destination. Constrain the approved origin, port, path and methods
to match the host's network access policy. Use host-controlled DNS and
egress because the callback receives the requested URI. The HTTP adapter
allows HTTPS and loopback HTTP. It rejects user information and fragments.
SQL remote file metadata uses the fixed label `remote`. Whole-file reads
report a null modification time. Transport, policy and manifest errors do
not include URLs, query strings, response bodies or callback exception text.

Reads with a configured manifest require it and keep one object version
across discovery and data reads. A manifest resolver that returns null
allows direct reads for that location. Remote COPY TO requires a manifest
and a granted local staging directory. It encodes the whole result into a
private staging file, checks the encoded byte limit, then sends a create-only
data PUT followed by a create-only manifest PUT. The local staging file is
removed on success, failure or cancellation. A canceled or failed data PUT
does not send the marker. If the marker PUT was already sent, a lost
acknowledgement can leave publication visible. Use a manifest-backed read
to determine the outcome. Database rollback cannot undo remote PUTs.
See [Bounded HTTP objects](HttpObjects.md).

## Live database attachments

The host registers a named `SqlLiveDatabase` on a `DatabaseConnection`.
Each granted table declares its SQL-visible schema and uses a reader such
as one of the provider adapters described in [Live Databases](LiveDatabases.md).
For example, register a table backed by an existing live SQLite connection.

```csharp
using ReactiveDB;

namespace Examples;

public static class LiveAttachment
{
    public static async Task RegisterAsync(
        DatabaseConnection connection,
        RelationalDatabase remoteConnection,
        CancellationToken cancellationToken)
    {
        var items = RelationalSqlTable.Create(
            [new ApplicationTableColumn("id", typeof(int))],
            (scan, token) => SqliteLive.ScanAsync(remoteConnection, "items", "main", scan, token));

        await connection.RegisterLiveDatabaseAsync(
            "source",
            new SqlLiveDatabase([new("items", items)]),
            cancellationToken);
    }
}
```

```sql
ATTACH 'live:source' AS remote (READ_ONLY);
SELECT id FROM remote.items WHERE id >= 2;
DETACH remote;
```

Use a qualified table name or select the live catalog using `USE`. The host
keeps ownership of provider connections and credentials. The live catalog
contains only the registered tables, with `SHOW DATABASES` listing the alias.
Table listings cover native catalog relations. The SQL bridge accepts
`int`, `long`, `double`, `decimal`, `bool` and `string` columns with
portable ASCII identifiers. The host declares types that match the
provider's returned values. Project or convert other types in the host
reader before registration.

The adapters parameterize supported integer filter comparisons. Other
predicates, including text comparisons whose collation can differ, are
evaluated locally. Provider reads see the live source and do not share a
snapshot with local databases. Provider failures are reported without
connection configuration or provider exception text.

Live attachments are read-only. One SQL transaction can write to only one
database. To change several writable native databases, use a separate
transaction for each. Those commits are independent, so a later failure does
not roll back an earlier commit. An explicit `BEGIN` on a connection requires
its default catalog, in which any schema can be selected. Open a connection with the writable database
as its primary to run an explicit transaction against that database.
See [Attached databases](Attachments.md).
