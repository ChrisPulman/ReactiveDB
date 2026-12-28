# SQLite access

Use `SqliteLive` from `ReactiveDB.Sqlite` to inspect a connected database through SQLite. Use `SqliteSnapshot` from `ReactiveDB` to read physical records from a stable database image.

## Live metadata

Pass an existing `RelationalDatabase`, a literal object name, an explicit schema such as `main`, and a cancellation token.

```csharp
using ReactiveDB;

namespace Examples;

public static class PrintMetadataExample
{
    public static async Task PrintMetadataAsync(RelationalDatabase database, CancellationToken cancellationToken)
    {
        await foreach (var index in SqliteLive.IndexesAsync(database, "Orders", "main", cancellationToken))
        {
            Console.WriteLine(index["name"]);
        }

        await foreach (var column in SqliteLive.IndexColumnsAsync(database, "IX_Orders_CustomerId", "main", cancellationToken))
        {
            Console.WriteLine(column["name"]);
        }

        await foreach (var foreignKey in SqliteLive.ForeignKeysAsync(database, "Orders", "main", cancellationToken))
        {
            Console.WriteLine(foreignKey["table"]);
        }
    }
}
```

Supply the object name and schema separately as literal, unquoted names. Object filters are bound as parameters; schema names used to select a SQLite catalog are quoted as identifiers. Blank names and embedded NUL characters are rejected before a connection opens.

| Method | Returned metadata | Ordering |
| --- | --- | --- |
| `SchemasAsync` | `sequence`, `schema_name`, `file_path` | SQLite attachment sequence |
| `ViewsAsync` | `view_name`, `definition` | Binary view name |
| `TriggersAsync` | `trigger_name`, `table_name`, `definition` | Binary trigger name |
| `TableOptionsAsync` | `schema_name`, `table_name`, `table_type`, `column_count`, `without_rowid`, `is_strict` | Binary table name |
| `CheckForeignKeysAsync` | `table_name`, `row_id`, `parent_table`, `foreign_key_id` | Binary table name, row identifier, foreign key identifier |
| `IndexesAsync` | `seq`, `name`, `unique`, `origin`, `partial` | `seq` |
| `IndexColumnsAsync` | `seqno`, `cid`, `name`, `desc`, `coll`, `key` | `seqno` |
| `ForeignKeysAsync` | `id`, `seq`, `table`, `from`, `to`, `on_update`, `on_delete`, `match` | `id`, then `seq` |

Index column metadata includes auxiliary columns. Interpret `cid` and `key` alongside `name` when inspecting expressions or row locators. Foreign key rows describe declarations and do not establish that enforcement is enabled or that existing data satisfies them.

Use `CheckForeignKeysAsync` to inspect existing violations separately from declarations:

```csharp
using ReactiveDB;

namespace Examples;

public static class InspectSqliteCatalogExample
{
    public static async Task InspectAsync(RelationalDatabase database, CancellationToken cancellationToken)
    {
        await foreach (var schema in SqliteLive.SchemasAsync(database, cancellationToken))
        {
            Console.WriteLine(schema["schema_name"]);
        }

        await foreach (var view in SqliteLive.ViewsAsync(database, "main", cancellationToken))
        {
            Console.WriteLine(view["view_name"]);
        }

        await foreach (var trigger in SqliteLive.TriggersAsync(database, "Orders", "main", cancellationToken))
        {
            Console.WriteLine(trigger["trigger_name"]);
        }

        await foreach (var table in SqliteLive.TableOptionsAsync(database, "main", cancellationToken))
        {
            Console.WriteLine($"{table["table_name"]}: STRICT={table["is_strict"]}, WITHOUT ROWID={table["without_rowid"]}");
        }

        await foreach (var violation in SqliteLive.CheckForeignKeysAsync(database, "Orders", "main", cancellationToken))
        {
            Console.WriteLine($"{violation["table_name"]} -> {violation["parent_table"]}, row={violation["row_id"]}");
        }
    }
}
```

`TableOptionsAsync` requires SQLite 3.37.0 or newer, where `pragma_table_list` was introduced. Its results can include views, virtual tables, shadow tables and SQLite catalog tables. Flags are provider numeric values, and `column_count` includes generated and hidden columns. A violation's `row_id` is null for a `WITHOUT ROWID` child table; `foreign_key_id` identifies the corresponding declaration from `ForeignKeysAsync`. This check reports foreign key violations without enabling enforcement or repairing data. It is not a full database integrity check. See the [SQLite PRAGMA reference](https://www.sqlite.org/pragma.html#pragma_table_list) and [foreign key check documentation](https://www.sqlite.org/pragma.html#pragma_foreign_key_check).

These helpers use the caller-selected ADO.NET provider and its SQLite runtime. Each enumeration opens its own connection, so configure attached databases in the connection factory when using a schema other than `main` or `temp`. A sequence of metadata calls is not one shared transaction or consistent snapshot. Schema discovery can expose database file paths; treat that metadata according to the application's access policy. No provider package or connection credentials are bundled by the adapter.

## Physical snapshot reads

```csharp
using ReactiveDB;

namespace Examples;

public static class ReadSnapshotExample
{
    public static async Task ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        await using var snapshot = await SqliteSnapshot.OpenAsync("archive.sqlite", cancellationToken);
        var row = await snapshot.ReadRowAsync("Orders", 42L, cancellationToken);
        var named = await snapshot.ReadNamedRowAsync("Orders", 42L, cancellationToken);

        await foreach (var item in snapshot.ReadRowRangeAsync("Orders", -10L, 100L, cancellationToken))
        {
            Console.WriteLine(item);
        }

        await foreach (var fields in snapshot.ReadIndexAsync("IX_Orders_CustomerId", cancellationToken))
        {
            Console.WriteLine(fields.Count);
        }
    }
}
```

`ReadRowAsync` returns null when the signed SQLite rowid is absent. `ReadRowRangeAsync` streams both bounds inclusively in signed rowid order and rejects an upper bound below the lower bound. Seeking traverses the physical table b-tree without materializing skipped row payloads. The key is the physical rowid. A declared primary key can have a different value. Use `ReadWithoutRowIdAsync` for `WITHOUT ROWID` tables.

`ReadNamedRowAsync` and `ReadNamedRowRangeAsync` perform the same seeks and apply the logical mapping from `ReadNamedRowsAsync`. They restore integer primary key aliases, supported defaults and generated values. A missing named point returns null. Both methods reject `WITHOUT ROWID` storage.

`ReadIndexAsync` accepts explicit and automatic secondary index names, matched without case sensitivity. It streams stored fields, including row locators, in physical storage order. For prefix and range lookups, use [SQLite index seeks](SqliteIndexSeeks.md). Both APIs return physical index records without loading table rows. A missing index raises `ArgumentException`. Duplicate catalog matches raise `InvalidDataException`. A table tree at the index root raises `NotSupportedException`.

Snapshot reads require a stable database image. A seek validates the pages and records it visits. It can skip corrupt pages outside the interval. Use a separate integrity check when validating an entire file.
