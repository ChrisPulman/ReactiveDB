# Iceberg snapshot history

The `ReactiveDB.Iceberg` package selects snapshots from caller-owned Iceberg metadata JSON streams. Use `ReadReferenceAsync` for a branch or tag and `ReadSnapshotAtAsync` for the table history at a given instant. Both return `Task<IcebergSnapshot?>` and accept a `CancellationToken`. The examples use standard .NET implicit usings. Open a fresh metadata stream for each selection.

## Select a branch or tag

```csharp
using ReactiveDB;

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
                Console.WriteLine(file.Path);
            }
        }
    }
}
```

This example opens local paths from trusted metadata. Applications using remote storage or other path schemes can supply their own resolver and enforce their own access policy. The built-in traversal supports Iceberg metadata format versions 1 and 2, Avro manifests, and Parquet data files. The reader checks the full manifest list before opening a data manifest. It buffers manifest paths and rejects a list with delete manifests before returning any descriptors or rows. Row deletes remain unsupported. Unsupported metadata versions, delete content, or non-Parquet data raise `NotSupportedException`. Removed manifest entries are ignored and duplicate live paths raise `FormatException`.
