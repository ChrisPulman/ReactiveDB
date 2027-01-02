# ReactiveDB

ReactiveDB is an embedded database for .NET 10 and .NET 11. Use typed tables, snapshot reads and asynchronous streams in C# without running a database server.

**0.1.0-beta.1 is a prerelease for evaluation.** APIs and file formats may change. Back up your data before upgrading. Production readiness is not guaranteed.

```sh
dotnet add package ReactiveDB --prerelease
```

## Query a series

```csharp
using ReactiveDB;

var database = new Database();
var rows = database.Current.QuerySql(
    "SELECT SUM(i) FILTER (i % 2 = 0) AS total FROM range(5) t(i)",
    CancellationToken.None);

await foreach (var row in rows)
{
    Console.WriteLine(row["total"]); // 6
}
```

## Calculate a moving sum

Pass this query to `database.Current.QuerySql` to sum the current value and up to two preceding values. The totals are 0, 1, 3, 6 and 9.

```sql
SELECT i, SUM(i) OVER (ORDER BY i ROWS 2 PRECEDING) AS total
FROM range(5) t(i)
ORDER BY i
```

Use `GROUPS` for offsets measured in groups of tied rows or `RANGE` for distances along a numeric ordering key. Window queries buffer their filtered input.

## Store and observe rows

```csharp
using ReactiveDB;

var orders = new Table<int, (int Id, decimal Total)>(order => order.Id);
await orders.InsertAsync([(1, 12m), (2, 8m)]);

await foreach (var order in orders.ReadAsync())
{
    Console.WriteLine($"{order.Id} = {order.Total}");
}
```

Use `WatchAsync()` for the current snapshot and subsequent changes. A slow subscriber may skip intermediate snapshots. For persistence, register the schema with source-generated JSON metadata and open a `.dbrx` file with `DatabaseFile.OpenAsync`. Share one open handle in one process. Use `DatabaseFile.PendingJournal` to check the segment count and byte size before a checkpoint. Keep the checkpoint and journal files together.

See the [user guide](https://github.com/ChrisPulman/ReactiveDB#readme) for transactions, Native AOT, reactive queries, supported SQL and storage limits.
