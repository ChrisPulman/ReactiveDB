# Typed SQLite snapshot migration

`SqliteMigration.ImportAsync` copies one rowid table from a caller-owned
`SqliteSnapshot` to a `Database` or `DatabaseFile`. It uses typed bulk inserts,
without reflection, native SQLite dependencies, SQL literals, or dynamic code.

Use [`ImportWithoutRowIdAsync`](SQLiteWithoutRowId.md) for primary-key storage. Both paths accept an immutable standalone export or an offline database and WAL pair opened with `SqliteSnapshot.OpenWalAsync`. See the [snapshot guide](SqliteSnapshots.md) for the overloads, WAL validation and consistency requirements. A stale or mismatched pair can be undetectable, so prepare both files together without active writers. Virtual tables and rollback journal recovery are unsupported. SQLite DDL, triggers, views,
indexes, defaults, constraints and sequences are not translated automatically.
Define and validate the destination schema explicitly.

## Catalog migration

`SqliteMigration.ImportTablesAsync` imports selected snapshot tables as SQL
tables into a `Database` or `DatabaseFile`. Pass an empty table list to select
all user tables. It profiles observed values before bulk insertion and publishes
the selected tables atomically; existing destination tables are not overwritten.
The caller retains ownership of the snapshot.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var source = await SqliteSnapshot.OpenAsync("telemetry.snapshot.sqlite", token);
var destination = new Database();
var result = await SqliteMigration.ImportTablesAsync(
    destination, source, [], batchRows: 4096, cancellationToken: token);
```

The import preserves primary keys, NOT NULL constraints, supported UNIQUE,
foreign key and CHECK constraints, and compatible inert literal defaults. CHECK
comparisons and `[NOT] BETWEEN` or `[NOT] IN` require an INTEGER or NUMERIC affinity source
column imported as `BIGINT` and signed 64-bit integer literals; `IS [NOT] NULL`
works on all columns. Predicates can use `NOT`, `AND`, `OR` and parentheses.
Unsupported CHECK predicates are omitted in full, and CHECK constraint names are
discarded. Retained checks are validated before all selected tables and batches
publish atomically. Generated columns become ordinary columns containing the
imported values. Supported
explicit simple secondary indexes are rebuilt after loading. Detached tables
and retained relationships are validated before atomic publication, including
self-references and cycles among selected tables. Unsupported constraint,
default and index forms are omitted, and triggers are not recreated. Source
schema SQL is parsed rather than executed. Review the resulting schema and
application semantics before using the migrated catalog. See [catalog migration](SqliteCatalogMigration.md)
for constraint, default and index restrictions, selection and publication details.

For schema inspection, `source.DescribeTableAsync(tableName, token)` returns
`SqliteTableInfo` with table flags and column metadata. `ReadNamedRowsAsync` and
`QuerySqliteAsync` expose logical dictionaries on the caller-owned snapshot.
Named reads restore rowid aliases, reorder WITHOUT ROWID storage into declaration
order, fill missing trailing fields from supported literal defaults, and expose
integer storage in REAL-affinity columns as `double`. Stored generated columns
are read from the record; virtual generated columns are evaluated for the
supported deterministic expression subset. Unsupported expressions are rejected.
Arbitrary default expression evaluation remains unsupported. See the
[snapshot guide](SqliteSnapshots.md) for the generated-expression limits.

For example, enumerate `source.QuerySqliteAsync("SELECT * FROM sqlite_scan('input', 'telemetry')", token)`.
The SQL adapter binds only `'input'` to that snapshot and rejects paths and mixed
tables. General SQL connectors remain unavailable. These APIs leave the typed
migration converters and their raw record contracts unchanged. See the
[snapshot guide](SqliteSnapshots.md) for metadata fields and ownership.

## Named and query migration

`SqliteMigration.ImportNamedAsync` and `SqliteMigration.ImportQueryAsync` have
overloads for both `Database` and `DatabaseFile`. Their argument order matches
`ImportWithoutRowIdAsync`, with destination, caller-owned snapshot, source string,
typed table definition, converter, options and cancellation token. The converter
receives `IReadOnlyDictionary<string, object?>` and constructs the typed destination
row. `ImportNamedAsync` takes a table name as its third argument and consumes
`ReadNamedRowsAsync`. `ImportQueryAsync` takes SQL as its third argument and consumes
`QuerySqliteAsync`.

For an application-defined `events` table and `ConvertEvent` dictionary converter,
use `await SqliteMigration.ImportNamedAsync(destination, source, "events", events, ConvertEvent, options, token)`.
For a query, use `await SqliteMigration.ImportQueryAsync(destination, source, "SELECT * FROM sqlite_scan('input', 'events')", events, ConvertEvent, options, token)`.
The query binds the supplied snapshot through `'input'` and rejects paths and
mixed tables. A registered durable `DatabaseFile` can be passed as `destination`
to either call. Keep the snapshot open and immutable throughout the import.

`ExpectedColumns` validates each logical dictionary's width. For named imports,
that width includes generated columns, restored aliases and missing trailing
fields filled by the named reader. For query imports, it is the projected result
width. The converter reads the dictionary's source column names or query aliases. `ExpectedRows`
validates the number of rows produced by the named read or query, including any
query filtering. Raw migration overloads validate physical record width: stored
generated columns occupy record fields, whereas virtual generated columns do not.

Both overloads use the same batching, append, result and publication rules as
`ImportAsync`. `Atomic = true` stages every batch and publishes once after all
validation succeeds. Conversion failures, width or row-count mismatches and
cancellation before publication publish nothing. With `Atomic = false`, earlier
committed batches remain after a later failure or cancellation. Durable imports
retain `DatabaseFile` acknowledgement and recovery semantics. Destination schema,
constraints and domain conversion remain application-owned.

## Telemetry example

This source schema is owned by the application:

```sql
CREATE TABLE telemetry (
    id INTEGER PRIMARY KEY,
    device TEXT NOT NULL,
    value REAL,
    recorded_ticks INTEGER NOT NULL
);
```

Use explicit column positions and conversions. The INTEGER PRIMARY KEY storage
slot is null in SQLite: its signed 64-bit value comes from `row.RowId`. Preserve
ordinary nulls rather than replacing them with zero or an empty string.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
const long wantedReadingId = 1;
const long expectedSourceRows = 1000; // Replace with the independently recorded source count.
const string supportedSourceDefinition = """
    CREATE TABLE telemetry (
        id INTEGER PRIMARY KEY,
        device TEXT NOT NULL,
        value REAL,
        recorded_ticks INTEGER NOT NULL
    )
    """;

var readings = new TableDefinition<long, Reading>("telemetry", static row => row.Id)
    .WithKeyColumn("id", static row => row.Id)
    .WithColumn("device", static row => row.Device)
    .WithColumn("value", static row => row.Value)
    .WithColumn("recorded_ticks", static row => row.RecordedTicks);

await using var source = await SqliteSnapshot.OpenAsync("telemetry.snapshot.sqlite", token);
var catalog = await source.ReadSchemaAsync(token).ToArrayAsync(token);
var entry = catalog.Single(item => item.Name == "telemetry" && item.Type == "table");
if (!string.Equals(entry.Sql, supportedSourceDefinition, StringComparison.Ordinal))
{
    throw new NotSupportedException("Source schema is not supported by this migration.");
}

var destination = new Database();
var result = await SqliteMigration.ImportAsync(
    destination, source, "telemetry", readings,
    static row => new Reading(
        row.RowId,
        (string)(row.Values[1] ?? throw new FormatException("Device is required.")),
        row.Values[2] switch
        {
            null => null,
            double value => value,
            long value => value,
            _ => throw new FormatException("Value must be numeric."),
        },
        (long)(row.Values[3] ?? throw new FormatException("Timestamp is required."))),
    new SqliteMigrationOptions
    {
        BatchRows = 4096,
        ExpectedColumns = 4,
        ExpectedRows = expectedSourceRows, // An independently known snapshot count.
    }, token);

// Typed tables maintain their primary-key index during bulk loading.
var snapshot = destination.Current.Open(readings).Current;
if (snapshot.Rows.TryGetValue(wantedReadingId, out var reading))
{
    Console.WriteLine(reading.Device);
}

internal sealed record Reading(long Id, string Device, double? Value, long RecordedTicks);
```

`supportedSourceDefinition` is the exact CREATE TABLE text from the application's
approved schema manifest. This strict comparison deliberately rejects unknown
definitions, including different column orders. The application owns semantic conversion
(e.g. timestamp units, Boolean conventions, decimal encoding, composite keys).
`ExpectedColumns` checks every physical record, including old records with fewer
fields after SQLite ALTER TABLE. Such records must be mapped deliberately.
Conversion/type failures, duplicate keys and expected-count mismatches throw;
atomic mode publishes neither the table nor any rows. Typed tables support the
primary-key index shown above. Secondary `CREATE INDEX` currently requires a
SQL-created table and is not supported on this typed destination.

For durable import, register `readings` in `DatabaseSchema` with source-generated
`JsonTypeInfo<Reading[]>`, open `DatabaseFile`, and pass it as `destination` to the
same method. Normal journal recovery and stable-storage barriers apply. Register
all tables required by the destination file before opening it.

## Live migration with a projected converter

The optional `ReactiveDB.Sqlite` adapter also imports a live table through a
caller-supplied provider. `SqliteLiveMigration.ImportProjectedAsync` accepts the
same destination, source handle, `(schema, table)` tuple, typed definition,
options and cancellation token as `SqliteLiveMigration.ImportAsync`, but its
converter is `Func<IDataRecord, TRow>`. See the [projected import example](LiveDatabases.md#projected-live-import).

An overload also accepts a `DatabaseFile` with its typed schema registered.
The converter must return an independent immutable row, handle provider values
and database nulls explicitly, and use the record only during the callback. It
can use ordinals and provider-supported typed accessors, so the application must
account for source column order and provider behavior. Ordinals can distinguish
duplicate column names. The named `ImportAsync` converter instead receives an
`IReadOnlyDictionary<string, object?>`, which allows mapping by column name.
Choose based on the mapping contract and measure the workload when performance
matters. Results depend on the provider and schema.

The projected overload uses the same batching, expected-count validation,
append and destination publication settings as live `ImportAsync`. Atomic
destination publication does not create a distributed transaction with the
source. With nonatomic batching, earlier committed batches can remain after a
failure or cancellation. The source handle remains caller-owned, and source
enumeration must not depend on the destination writer. See [live databases](LiveDatabases.md)
for provider and connection ownership requirements.

`ExpectedColumns`, when supplied, validates the record width on every row.
`ExpectedRows` validates the total number of source rows.

## Publication and recovery

`Atomic = true` is the default: all batches stage inside one transaction, the
expected row count is reconciled after enumeration, and exactly one catalog
version is published. The transfer buffer holds at most `BatchRows` converted
rows; the destination transaction still retains the entire staged table and its
normal immutable index. This is bounded buffering, not constant total memory.
There is no automatic conflict retry: a stale in-memory base aborts the import.

`Atomic = false` commits each batch separately. A successful result reports the
number of committed rows, nonempty insert batches and final catalog version.
Failure throws and produces no success result. Earlier batches remain committed;
the current pending batch is withheld on count mismatch. Inspect the destination
snapshot to reconcile partial data. Restart into a new table or explicitly
remove partial rows before retrying. Blind append retries can collide with keys.
Cancellation follows the same publication boundaries. Durable publication errors
retain the existing `DatabaseFile` acknowledgement/recovery semantics.

`Append = true` opens an existing typed table and rejects duplicate keys rather
than overwriting them. Otherwise the table must not exist and is created even for
an empty successful source. Source streams and snapshots remain caller-owned.

## Benchmark

`SqliteMigrationBenchmarks` compares a transaction per row with atomic bulk and
batch-commit migration over the same real 71-row SQLite reference snapshot,
including schema reads and typed key mapping in each case:

```powershell
dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*SqliteMigrationBenchmarks*' --job short
```

Report latency and allocated bytes together. The small fixture exposes transaction
and allocation overhead; it does not establish throughput for large telemetry
files or durable storage. No benchmark number should be treated as a release
performance gate without representative data and hardware.

Observed ShortRun results on 2026-12-19, Windows 11 x64, Intel i7-12650H,
.NET 10.0.14, SDK 11.0.100, `DOTNET_PROCESSOR_COUNT=3`:

| Method | Mean | 99.9% interval half-width | Allocated per import |
| --- | ---: | ---: | ---: |
| One transaction per row | 89.51 us | 223.09 us | 164.73 KB |
| Atomic typed bulk | 36.49 us | 41.91 us | 51.68 KB |
| Committed typed batches | 43.46 us | 119.55 us | 55.84 KB |

These are three measured iterations on a shared validation workstation. The
broad timing intervals overlap; they do not establish a statistically reliable
speedup. The observed atomic path allocated about 69% fewer managed bytes.
Repeat with representative telemetry volumes and longer isolated runs before
setting latency or throughput budgets.
