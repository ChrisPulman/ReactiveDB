# SQLite access

Use `SqliteLive` from `ReactiveDB.Sqlite` to inspect a connected database through SQLite. Use `SqliteSnapshot` from `ReactiveDB` to read physical records from a stable database image.

## Live metadata

Pass an existing `RelationalDatabase`, a literal object name, an explicit schema such as `main`, and a cancellation token.

```csharp
using ReactiveDB;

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

Names are bound as parameter values. Supply the object name and schema separately.

| Method | Returned metadata | Ordering |
| --- | --- | --- |
| `IndexesAsync` | `seq`, `name`, `unique`, `origin`, `partial` | `seq` |
| `IndexColumnsAsync` | `seqno`, `cid`, `name`, `desc`, `coll`, `key` | `seqno` |
| `ForeignKeysAsync` | `id`, `seq`, `table`, `from`, `to`, `on_update`, `on_delete`, `match` | `id`, then `seq` |

Index column metadata includes auxiliary columns. Interpret `cid` and `key` alongside `name` when inspecting expressions or row locators. Foreign key rows describe declarations and do not establish that enforcement is enabled or that existing data satisfies them.

## Physical snapshot reads

```csharp
using ReactiveDB;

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
