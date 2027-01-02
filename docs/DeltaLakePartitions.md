# Delta Lake partitions

Reference `ReactiveDB.DeltaLake` and import the `ReactiveDB` namespace to read a Delta Lake snapshot. `DeltaLakeSnapshot.LoadAsync` replays JSON transaction log commits from version zero through the requested version and records the active Parquet files and their partition values. Supply a resolver that opens a fresh readable stream for each requested table-relative path. The reader disposes those streams.

The example below loads version 12, inspects the active file partitions and reads rows from the `west` region. The predicate receives the typed partition values from the transaction log. Files that do not match are skipped before their data streams are opened.

```csharp
using ReactiveDB;

namespace Examples;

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

Partition values follow the [Delta protocol](https://github.com/delta-io/delta/blob/master/PROTOCOL.md#partition-value-serialization), come from the transaction log and are converted according to the table schema using invariant formatting. Supported Spark Delta primitive types are `string`, `binary`, `byte`, `short`, `integer`, `long`, `float`, `double`, `boolean`, `date`, `timestamp`, `timestamp_ntz` and `decimal(precision, scale)`. Integer types map to `sbyte`, `short`, `int` and `long` respectively. Floating-point values map to `float` and `double` and must be finite. Decimal values with precision from 1 through 28 map to `decimal`. Values with precision from 29 through 38 map to `ExactDecimal` with the declared scale. The scale must be from zero through the precision.

Binary values map each JSON-decoded code point from 0 through 255 to a byte in a `byte[]`. A separate array copy is supplied for each getter call, predicate invocation and restored row.

Dates map to `DateOnly` and timestamps map to `DateTime`. A timestamp with a `Z` suffix has `DateTimeKind.Utc` and an unzoned timestamp has `DateTimeKind.Unspecified`. A `timestamp_ntz` value uses a strict space-separated date and time with no zone and zero through six fractional second digits. It maps to a `DateTime` with `DateTimeKind.Unspecified`. Null and empty partition strings both map to `null`, including for string partitions. Malformed or out-of-range partition values raise `FormatException`.

## Scope and resource access

To inspect retained log versions without loading a snapshot, use the [Delta Lake history APIs](DeltaLakeHistory.md).

The reader supports Parquet tables using legacy Delta reader protocol version 1 with writer versions 1 through 6, or writer version 7 with writer features that do not require reader support. The `timestamp_ntz` type requires reader version 3 and writer version 7, with `timestampNtz` listed in both `readerFeatures` and `writerFeatures`. The reader also supports the features `columnMapping`, `deletionVectors`, `v2Checkpoint` and `vacuumProtocolCheck` and rejects every other reader feature. The overload of `LoadAsync` with `listFiles` starts at a checkpoint, so it also reads a table whose older commits are gone. The other overload needs the JSON log history from version zero. The reader rejects unsafe relative data paths, but the application must still restrict the resolver to trusted table roots and validate resolved paths, encoded components, symbolic links and redirects. Enforce cancellation and resource limits in the resolver.
