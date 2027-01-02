# Iceberg snapshot history

The `ReactiveDB.Iceberg` package selects snapshots from caller-owned Iceberg metadata JSON streams. Use `ReadReferenceAsync` for a branch or tag and `ReadSnapshotAtAsync` for the table history at a given instant. Both return `Task<IcebergSnapshot?>` and accept a `CancellationToken`. The examples use standard .NET implicit usings. Open a fresh metadata stream for each selection.

## Select a branch or tag

```csharp
using ReactiveDB;

namespace Examples;

public static class ReleaseReference
{
    public static async Task ReadAsync(CancellationToken cancellationToken)
    {
        using var metadata = File.OpenRead("metadata.json");
        IcebergSnapshot? snapshot = await IcebergTable.ReadReferenceAsync(
            metadata,
            "release",
            cancellationToken);

        if (snapshot is not null)
        {
            Console.WriteLine($"Snapshot {snapshot.SnapshotId}");
        }
    }
}
```

Reference names are case-sensitive. Both branch and tag references select the snapshot identified by the reference. If `main` has no explicit reference, it selects the current snapshot. An empty table returns `null` for this implicit `main`. A missing named reference or malformed reference metadata raises `FormatException`, as does a reference to a missing snapshot. An explicit `main` must be a branch matching the current snapshot.

## Select an instant

```csharp
using ReactiveDB;

namespace Examples;

public static class HistoricalSnapshot
{
    public static async Task ReadAsync(CancellationToken cancellationToken)
    {
        var instant = new DateTimeOffset(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);
        using var metadata = File.OpenRead("metadata.json");
        IcebergSnapshot? snapshot = await IcebergTable.ReadSnapshotAtAsync(
            metadata,
            instant,
            cancellationToken);

        if (snapshot is null)
        {
            Console.WriteLine("No retained log entry covers that instant.");
        }
    }
}
```

The snapshot log records changes to the current snapshot, including rollbacks. Selection uses the last log entry at or before the requested instant. Log timestamps must be nondecreasing. When entries share a timestamp, the last entry wins. A time before the first entry returns `null`, as does a missing or empty `snapshot-log`. The reader does not fall back to the current snapshot or infer history from snapshot creation timestamps. A selected log entry whose snapshot is missing raises `FormatException`.

## Read files or rows from a selected snapshot

The selection methods read metadata only. Pass a non-null snapshot to `ReadDataFilesAsync` to enumerate live data file descriptors, or to `ReadAsync` to read rows. Supply a resolver that opens each manifest list, manifest, and, for `ReadAsync`, data file path. The resolver receives the path and cancellation token. The reader disposes the streams it obtains from the resolver, while the caller owns the metadata stream.

```csharp
using ReactiveDB;

namespace Examples;

public static class MainFiles
{
    public static async Task ReadAsync(CancellationToken cancellationToken)
    {
        using var metadata = File.OpenRead("metadata.json");
        var snapshot = await IcebergTable.ReadReferenceAsync(metadata, "main", cancellationToken);

        if (snapshot is not null)
        {
            static ValueTask<Stream> OpenPath(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return ValueTask.FromResult<Stream>(File.OpenRead(path));
            }

            await foreach (var file in IcebergTable.ReadDataFilesAsync(snapshot, OpenPath, cancellationToken))
            {
                Console.WriteLine($"{file.Format}: {file.Path}");
            }
        }
    }
}
```

This example opens local paths from trusted metadata. Applications using remote storage or other path schemes can supply their own resolver and enforce their own access policy. Each resolver call must provide a stream suitable for the file being read. The traversal disposes each returned stream, including data streams, so do not reuse a shared stream. ORC data requires a readable, seekable stream. The resolver owns the choice of storage and controls access to the opaque paths supplied by the metadata.

## Mixed data formats

The built-in traversal supports Iceberg metadata format versions 1, 2 and 3, Avro manifests, and Parquet, Avro and ORC data files, including a mixture within one snapshot. `IcebergDataFile.Format` reports `IcebergFileFormat.Parquet`, `.Avro` or `.Orc`. A manually constructed descriptor defaults to `Parquet`. The manifest's `file_format` selects the data reader independently of the file extension. Matching ignores case. The resolver must return contents matching the declared format. Unsupported data formats raise `NotSupportedException`.

`IcebergTable.ReadAsync` yields dictionaries from the selected format's reader. Parquet values use its CLR mappings, Avro values use `AvroFile.ReadLogicalAsync` and its recognized logical mappings, and ORC values use `OrcFile.ReadAsync` and its ORC mappings. Check the CLR type of each value when reading mixed files. For example, Avro and ORC use different decimal wrappers. See [Avro interchange](AvroInterchange.md) and [ORC reading](OrcInterchange.md) for their respective values and limits.

`ReadDataFilesAsync` consumes the full manifest list and rejects delete manifests before returning any descriptors. `ReadAsync` consumes the full manifest list and indexes live v2 deletes before opening data files. Position-delete files can use Avro, ORC or Parquet. The reader matches each delete to a data row by ordinal file path and zero-based row position. The partition spec ID and partition values must also match, and the delete's data sequence number must be equal to or newer than the data file's sequence number. The index is limited to one million unique (file path, position) pairs across all partitions.

To apply v2 equality deletes, use `IcebergTable.ReadAsync(snapshot, resolver, resolveField, cancellationToken)`. The `resolveField` callback is a `Func<string, int, IReadOnlyList<string>?>` that maps a file path and stable field ID to the exact component names in that file, including nested struct fields. Return `null` only when the field is absent from an older data file, where its value defaults to null. Every equality key must resolve in its delete file. The overload without this callback rejects equality deletes.

An unpartitioned equality delete applies globally; otherwise, the data file must have the same partition spec ID and partition values. The delete's data sequence number must be strictly newer than the data file's. Null matches null, integer and long values compare across promotion, and binary values compare by content. Float and double equality keys are unsupported. Equality deletes are limited to 256 fields and one million delete rows. Unsupported metadata versions or delete content raise `NotSupportedException`.

Decimal equality keys compare across `decimal`, `ExactDecimal`, `AvroDecimal`, and `OrcDecimal` representations by normalized value, up to 38 digits without rounding. Timestamp keys support `DateTime`, `DateTimeOffset`, `NanosecondTimestamp`, and `OrcTimestamp`. UTC and unspecified `DateTime` values have distinct clock identities; `DateTimeOffset` values normalize to UTC. ORC timestamps count seconds from 2015 and represent either an instant or a naive timestamp; naive timestamps require a writer time zone of `UTC`, `Etc/UTC`, or `GMT`. Local `DateTime` values and unknown ORC writer time zones are rejected. `AvroNanoseconds` without clock identity is unsupported as an equality key.

Removed manifest entries are ignored and duplicate live data paths raise `FormatException`. Data files are read as traversal progresses, so a later file failure can follow rows already returned. Stage rows if an application requires all-or-nothing publication.
