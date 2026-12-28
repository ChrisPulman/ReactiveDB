# Reading and migrating SQLite WITHOUT ROWID snapshots

`SqliteSnapshot.ReadWithoutRowIdAsync` reads physical records from a SQLite
`WITHOUT ROWID` table in an immutable standalone or WAL snapshot. Use
`SqliteMigration.ImportWithoutRowIdAsync` to map those records into a typed
ReactiveDB table. The snapshot stays caller-owned in both cases.

## Prepare the snapshot

Create a consistent standalone export using SQLite's backup or export tooling
while SQLite coordinates its writers. Do not copy a live database file while
writers are active. The reader does not acquire SQLite transaction locks or recover
rollback journals. `OpenAsync` requires a rollback-mode standalone snapshot and its
file overload rejects journal, WAL and shared-memory sidecars and WAL-mode headers.
For an offline database and WAL pair, use `OpenWalAsync` and capture both inputs
together without active writers. It reads valid frames through the last valid commit.
A supplied stream must be readable, seekable and immutable until the snapshot is
disposed. See [SQLite standalone snapshots](SqliteSnapshots.md) for ownership,
format limits and consistency requirements.

For the examples below, the source application's approved schema follows.

```sql
CREATE TABLE events (
    value TEXT,
    sensor INTEGER,
    tick INTEGER,
    PRIMARY KEY(sensor, tick DESC)
) WITHOUT ROWID;
```

## Physical values

Open the export with `await using var snapshot = await SqliteSnapshot.OpenAsync("events.snapshot.sqlite", token);`.
Enumerate `snapshot.ReadWithoutRowIdAsync("events", token)` with `await foreach`.
It returns an `IAsyncEnumerable<IReadOnlyList<object?>>`. Each list contains the physical record values. For this
schema the order is **`[sensor, tick, value]`**, even though `value` appears
first in the declaration. The primary-key columns precede the remaining columns
in the physical record. `DESC` is part of the key definition. It does not reverse
the positions in the list. Do not assume that declaration order or `SELECT *`
order matches physical order.

Physical values use SQLite storage classes including `null`, `long`, `double`, `string`,
and `byte[]`. Check each value and preserve meaningful nulls. The raw API leaves
declared types, defaults and column-name mapping to the caller. Validate the actual source schema against an application-owned
schema manifest before interpreting positions, especially after schema changes.
The catalog can be inspected with `snapshot.ReadSchemaAsync(token)`. Compare the
`Sql` of the table entry with the exact approved `CREATE TABLE` text. Reject an
unknown definition rather than silently mapping its positions.

For logical columns, `DescribeTableAsync("events", token)` exposes declaration and
storage ordinals in `SqliteTableInfo.Columns`. `ReadNamedRowsAsync("events", token)`
returns dictionaries in logical column order, mapping `[sensor, tick, value]` into
`value`, `sensor`, `tick`. Named reads restore rowid aliases where applicable,
apply supported literal defaults to missing trailing fields, and return integer
storage in REAL-affinity columns as `double`. Stored generated values retain their
physical slots. Virtual generated values have no physical slot and are evaluated
for named reads using the supported expression subset. Generated column metadata
includes `GeneratedSql`, `IsStored` and `IsVirtual`. A virtual column has
`StorageOrdinal` -1. Arbitrary default expression evaluation is unsupported.
The raw migration converter below
continues to receive physical values. See [named snapshot reads](SqliteSnapshots.md).

## Migrate the example

The following example imports three records from a snapshot created with the exact definition shown above. Replace the expected count with a count recorded independently during export.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("events.snapshot.sqlite", token);
const string schema = """
    CREATE TABLE events (
        value TEXT,
        sensor INTEGER,
        tick INTEGER,
        PRIMARY KEY(sensor, tick DESC)
    ) WITHOUT ROWID
    """;
var catalog = await snapshot.ReadSchemaAsync(token).ToArrayAsync(token);
var entry = catalog.Single(item => item.Name == "events" && item.Type == "table");
if (!string.Equals(entry.Sql, schema, StringComparison.Ordinal))
{
    throw new InvalidDataException("Unexpected events schema.");
}

var destination = new Database();
var events = new TableDefinition<(long, long), Reading>(
    "events", static row => (row.Sensor, row.Tick));
var options = new SqliteMigrationOptions { ExpectedColumns = 3, ExpectedRows = 3 };
var result = await SqliteMigration.ImportWithoutRowIdAsync(
    destination, snapshot, "events", events,
    static values => new Reading(
        (long)(values[0] ?? throw new InvalidDataException("Missing sensor.")),
        (long)(values[1] ?? throw new InvalidDataException("Missing tick.")),
        (string?)values[2]),
    options, token);
Console.WriteLine(result);

internal sealed record Reading(long Sensor, long Tick, string? Value);
```

The converter receives the same physical list as the reader. In this example it
rejects missing or differently typed keys and preserves a null `value`. Adapt the
conversion and validation to the source application's domain. A changed schema
or a record with a different width must be handled explicitly. `ExpectedColumns`
checks each physical record, while `ExpectedRows` reconciles the independently
known count. A mismatch or conversion failure throws.

The destination key identifies rows by both `sensor` and `tick`. It does not
automatically reproduce SQLite's descending sort order, collations, constraints,
indexes, triggers, defaults, or other schema semantics. Define and validate any
required destination behavior separately. For a durable destination, register the
typed definition with source-generated serialization metadata in `DatabaseSchema`,
open a `DatabaseFile`, and pass it to the corresponding overload. See
[typed SQLite migration](SqliteMigration.md) for the durable setup and options.

## Publication and recovery

The import uses the same options and publication rules as `ImportAsync`.
`Atomic = true` is the default. The transfer stages all batches in one transaction
and publishes once after validation. A failure or cancellation before publication
publishes nothing. `BatchRows` bounds the converted transfer buffer, while the
transaction still retains the staged destination data.

With `Atomic = false`, completed batches remain committed after a later failure
or cancellation. Inspect and reconcile the destination before retrying. Blindly
appending can collide with existing keys. `Append = true` targets an existing
typed table and rejects duplicate keys. Otherwise the import creates the table,
including for an empty successful source. A successful result reports rows,
batches and the acknowledged destination version. Keep the source immutable
and undisposed for the entire enumeration or import.
