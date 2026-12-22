# Delta Lake partitions

Reference `ReactiveDB.DeltaLake` and import the `ReactiveDB` namespace to read a Delta Lake snapshot. `DeltaLakeSnapshot.LoadAsync` replays JSON transaction log commits from version zero through the requested version and records the active Parquet files and their partition values. Supply a resolver that opens a fresh readable stream for each requested table-relative path. The reader disposes those streams.

The example below loads version 12, inspects the active file partitions and reads rows from the `west` region. The predicate receives the typed partition values from the transaction log. Files that do not match are skipped before their data streams are opened.

```csharp
using ReactiveDB;

public static class DeltaPartitionExample
{
    public static async Task ReadWestAsync(
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken token)
    {
        var snapshot = await DeltaLakeSnapshot.LoadAsync(12, resolver, token);

        foreach (var path in snapshot.ActiveFiles)
        {
            IReadOnlyDictionary<string, object?> partitions = snapshot.GetPartitionValues(path);
            Console.WriteLine($"{path} {partitions["region"]}");
        }

        await foreach (var row in snapshot.ReadPartitionsAsync(
            resolver,
            partitions => partitions.TryGetValue("region", out var region) && region is "west",
            token))
        {
            Console.WriteLine(row["region"]);
        }
    }
}
```

`ReadAsync(resolver, token)` reads all active files. Both read methods restore logical partition columns in the returned row dictionaries, using the file’s log entry. If a physical column shares a partition name, ignoring case, the reader raises `FormatException`. `ReadPartitionsAsync` applies its predicate to each file's partition dictionary, once before opening the file. Use `GetPartitionValues(path)` with a path from `ActiveFiles` to inspect the values for that file.

## Partition types

Partition values follow the [Delta protocol](https://github.com/delta-io/delta/blob/master/PROTOCOL.md#partition-value-serialization) and come from the transaction log and are converted according to the table schema using invariant formatting. Supported Spark Delta primitive types are `string`, `byte`, `short`, `integer`, `long`, `float`, `double`, `boolean`, `date`, `timestamp` and `decimal(precision, scale)`. Integer types map to `sbyte`, `short`, `int` and `long` respectively. Floating-point values map to `float` and `double` and must be finite. Decimal values map to `decimal` with precision from 1 through 28 and scale from zero through precision.

Dates map to `DateOnly` and timestamps map to `DateTime`. A timestamp with a `Z` suffix has `DateTimeKind.Utc` and an unzoned timestamp has `DateTimeKind.Unspecified`. Null and empty partition strings both map to `null`, including for string partitions. Malformed or out-of-range partition values raise `FormatException`.

## Scope and resource access

The reader supports Parquet tables using Delta reader protocol version 1. It needs the JSON log history from version zero and does not read checkpoint-only histories. Deletion vectors, advanced protocol features and Delta table feature configuration remain unsupported. The reader rejects unsafe relative data paths, but the application must still restrict the resolver to trusted table roots and validate resolved paths, encoded components, symbolic links and redirects. Enforce cancellation and resource limits in the resolver.
