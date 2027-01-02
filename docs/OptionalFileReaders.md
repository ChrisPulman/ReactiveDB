# Optional file readers

Version 0.1.0-beta.1 is a prerelease for evaluation. It is not a stable release and does not promise production readiness.

Install the reader you need:

```shell
dotnet add package ReactiveDB.Excel --prerelease
dotnet add package ReactiveDB.Avro --prerelease
dotnet add package ReactiveDB.Orc --prerelease
dotnet add package ReactiveDB.Iceberg --prerelease
dotnet add package ReactiveDB.DeltaLake --prerelease
```

These optional packages target .NET 10 and .NET 11. Install the package for the files you consume and import the `ReactiveDB` namespace. The embedded database has no dependency on any of these readers.

| Package | Entry point | Supported scope |
| --- | --- | --- |
| ReactiveDB.Excel | [`ExcelWorkbook.ReadAllAsync` and `ExcelWorkbook.WriteSheetsAsync`](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/ExcelInterchange.md) | Multi-sheet XLSX export, sheet discovery and ordered row scans, including sparse cells and stored values. This reader does not evaluate formulas or load legacy XLS files. |
| ReactiveDB.Avro | [`AvroFile.ReadAsync` and `AvroFile.WriteAsync`](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/AvroInterchange.md) | [Indexed ranges](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/AvroIndex.md) and sequential object container records with uncompressed, deflate, Snappy or Zstandard blocks. The maximum block size is 64 MiB. |
| ReactiveDB.Orc | [`OrcFile.ReadMetadata` and `OrcFile.ReadAsync`](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/OrcInterchange.md) | Metadata and row reads for uncompressed, zlib, Snappy, LZO, LZ4 and Zstandard files. |
| ReactiveDB.Iceberg | `IcebergTable.ReadSnapshotAsync`, `ReadDataFilesAsync`, `ReadAsync` | Version 1, 2 and 3 metadata, Avro manifests, and Avro, ORC and Parquet data. `ReadAsync` applies v2 position deletes and, with a field resolver, equality deletes; `ReadDataFilesAsync` rejects delete manifests. |
| ReactiveDB.DeltaLake | `DeltaLakeSnapshot.LoadAsync`, `GetPartitionValues`, `ReadAsync`, `ReadPartitionsAsync` | Read Parquet tables from the JSON commits or, with a function that lists the log files, from a checkpoint. Column mapping and deletion vectors are supported. Filter files by typed partition values before opening them. Tables that need other reader features are rejected. |

Iceberg also supports [mixed Avro, ORC and Parquet snapshots](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/IcebergHistory.md).

## Read an ORC file

Pass a seekable file stream. The caller retains ownership. This example counts non-null readings without collecting an entire result set.

```csharp
using ReactiveDB;

namespace Examples;

public static class OrcExample
{
    public static async Task<long> CountReadingsAsync(Stream input, CancellationToken token)
    {
        long count = 0;
        await foreach (var row in OrcFile.ReadAsync(input, token))
        {
            if (row.TryGetValue("reading", out var value) && value is not null)
            {
                count++;
            }
        }

        return count;
    }
}
```

## Project an ORC page

This example skips ten rows and reads at most one hundred, selecting two root fields and limiting decoded stripe data to 32 MiB.

```csharp
using ReactiveDB;

namespace Examples;

public static class OrcPage
{
    public static async Task PrintAsync(Stream input, CancellationToken token)
    {
        var options = new OrcReadOptions
        {
            Columns = ["a", "b"],
            Offset = 10,
            Limit = 100,
            MaximumDecodedStripeBytes = 32 * 1024 * 1024
        };

        await foreach (var row in OrcFile.ReadAsync(input, options, token))
        {
            Console.WriteLine($"{row["a"]} {row["b"]}");
        }
    }
}
```

## Read an XLSX worksheet

```csharp
using ReactiveDB;

namespace Examples;

public static class PrintSheetExample
{
    public static async Task PrintSheetAsync(Stream input, string name, CancellationToken token)
    {
        await foreach (var cells in ExcelWorkbook.ReadAsync(input, name, token))
        {
            Console.WriteLine(string.Join(" | ", cells));
        }
    }
}
```

## Read an Avro container

```csharp
using ReactiveDB;

namespace Examples;

public static class PrintReadingsExample
{
    public static async Task PrintReadingsAsync(Stream input, CancellationToken token)
    {
        await foreach (var record in AvroFile.ReadAsync(input, token))
        {
            Console.WriteLine(record["device_id"]);
        }
    }
}
```

## Resolve table resources

Iceberg snapshots can mix Parquet, Avro and ORC data. The manifest selects the
reader for each file, even when the path has a misleading extension. Avro uses
`AvroFile.ReadLogicalAsync` and ORC uses `OrcFile.ReadAsync`. Each reader keeps
its own compression support, validation limits and CLR representations.
`IcebergDataFile.Format` identifies the declared encoding. Descriptors created
with the original three arguments default to Parquet.

For equality deletes, use the `ReadAsync` overload with a field resolver that
maps each file path and stable field ID to its exact field-name components. The
overload without a field resolver rejects equality deletes. See the Iceberg
history guide for resolution rules and equality-delete limits.

### Equality across file formats

Equality deletes compare `decimal`, `ExactDecimal`, `AvroDecimal` and
`OrcDecimal` by their normalized decimal value, up to 38 digits, without
rounding. Timestamp comparisons preserve the distinction between UTC and
unspecified `DateTime` values. `DateTimeOffset` values normalize to UTC;
`NanosecondTimestamp` values retain their instant or naive clock identity.
`OrcTimestamp` seconds are measured from 2015 and represent an instant, or a
naive timestamp only when the writer timezone is `UTC`, `Etc/UTC` or `GMT`.
Local `DateTime` values and unknown ORC writer timezones are rejected.
`AvroNanoseconds` values without clock identity are unsupported.

See [Iceberg history and data files](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/IcebergHistory.md) for resolver ownership,
schema evolution limits and delete-file support.

The application controls access to manifests, logs and data files. Supply a resolver returning a fresh readable stream for each requested location. Restrict access to trusted table roots and approved storage accounts. Validate resolved paths, including encoded components, symbolic links and redirects, before opening a resource. Enforce cancellation and size limits in the resolver.

The Excel, ORC, Avro, Iceberg and Delta Lake packages each have a `CreateSqlReader` method, which makes their files available to SQL. Iceberg and Delta Lake tables are read-only.
