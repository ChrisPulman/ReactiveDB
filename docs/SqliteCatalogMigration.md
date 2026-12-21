# SQLite catalog migration

`SqliteMigration.ImportTablesAsync` imports selected tables from an immutable `SqliteSnapshot` into SQL tables in a `Database` or `DatabaseFile`. It profiles logical source rows first, then reads them again and inserts them in batches. All selected tables publish together in one destination transaction. An existing destination table is never overwritten.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var source = await SqliteSnapshot.OpenAsync("export.sqlite", token);
var destination = new Database();

var result = await SqliteMigration.ImportTablesAsync(
    destination, source, new[] { "devices", "readings" },
    batchRows: 1024, cancellationToken: token);
Console.WriteLine($"Imported {result.Rows} rows in {result.Batches} batches at version {result.Version}.");
```

Replace the file and table names with those in your export. Pass `Array.Empty<string>()` instead of the list to select all user tables. Internal `sqlite_` tables are excluded. Requested names are matched without regard to case. Duplicate or missing requests, ambiguous catalog names, an empty selection and selected virtual or rootless tables are rejected.

The source remains caller-owned and must stay open and immutable across both passes. Prepare a consistent standalone export or an offline database and WAL pair as described in [SQLite snapshots](SqliteSnapshots.md). A `DatabaseFile` can be passed as the destination instead, using its normal durable transaction and acknowledgement path. The result reports total rows, nonempty batches, the acknowledged version and `Atomic`. A failure or cancellation before publication leaves the selected tables unpublished. The loader builds detached tables before opening the destination write. The batch size bounds the temporary insert buffer. All selected tables occupy memory until publication. Choose a typed migration if you need a different storage policy.

## Column types and constraints

The first pass profiles non-null logical values, including restored rowid aliases, supported defaults and generated values. The destination declaration is based on observed storage, rather than merely copying SQLite's declared type.

| Observed values | Destination declaration |
| --- | --- |
| Integers only | `BIGINT` |
| Reals, optionally mixed with exactly representable integers | `DOUBLE` |
| Text only | `VARCHAR` |
| Blobs only | `BLOB` |

A mixture of integer and real values is rejected if any integer cannot be represented exactly as a `DOUBLE`. Other mixed storage families are rejected rather than silently converted. Null values do not determine the profile. For an empty or all-null column, source affinity selects `BIGINT` for integer, `DOUBLE` for numeric or real, `VARCHAR` for text, and `BLOB` for blob or strict `ANY` affinity.

Table and column names must be plain ASCII identifiers beginning with a letter or underscore and continuing with letters, digits or underscores. Primary key columns and their order and non-null declarations are carried into the destination schema. A source primary key containing nulls fails validation because destination keys are required. A rowid alias is copied as a key without automatic numbering for future inserts. Stored and virtual generated columns become ordinary destination columns containing their logical values. Virtual expressions must be supported by the snapshot reader. See [generated columns](SqliteSnapshots.md#generated-columns) for expression limits.

Defaults, triggers, foreign keys, secondary indexes and other source schema behavior are not recreated. Review the imported schema and define any required destination behavior separately. Use the [typed migration APIs](SqliteMigration.md) when application-owned row conversion or an explicitly registered typed destination is required.
