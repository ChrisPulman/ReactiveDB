# Atomic Arrow imports into a ReactiveDB file

Use `InsertArrowFileAsync` for a seekable Arrow IPC file with a footer. Use `InsertArrowStreamAsync` for a sequential IPC stream, including a message produced by [leased export](arrow-managed-export.md). Both methods leave the source open.

## Import sensor IDs

This example expects an Arrow IPC file named `sensors.arrow` with unique, non-null signed 32-bit IDs in the first column. Start with a fresh `sensors.dbrx`. For subsequent imports into the same database, supply new IDs. The generated JSON metadata lets ReactiveDB recover the typed table when the application reopens the database.

```csharp
using System;
using System.IO;
using System.Text.Json.Serialization;
using System.Threading;
using ReactiveDB;

var sensors = new TableDefinition<int, int>("sensors", static id => id)
    .WithColumn("id", static id => id);
var schema = new DatabaseSchema().Register(sensors, SensorJson.Default.Int32Array);
var limits = new ArrowReadLimits(16 * 1024 * 1024, 100_000, 500_000);
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
await using var source = File.OpenRead("sensors.arrow");
await using var file = await DatabaseFile.OpenAsync("sensors.dbrx", schema, deadline.Token);
var create = file.Current.Version == 0;
var version = await file.WriteAsync(async (tx, token) =>
{
    var table = create ? tx.Create(sensors) : tx.Open(sensors);
    await table.InsertArrowFileAsync(
        source,
        limits,
        static (batch, row) => batch.GetValue(row, 0) is int id
            ? id
            : throw new InvalidDataException("Expected a non-null Int32 sensor ID."),
        token);
}, deadline.Token);
Console.WriteLine($"Committed database version {version}");

[JsonSerializable(typeof(int[]))]
internal sealed partial class SensorJson : JsonSerializerContext;
```

The projector receives a [managed batch](ArrowManagedBatch.md) and a zero-based row index that restarts in each batch. The insert stages all projected rows before publication. The version returned by `file.WriteAsync` identifies the database commit. Await it before acknowledging the input to a sender.

Malformed input, a limit violation, a projection exception, a duplicate key or cancellation before publication aborts the transaction. Earlier batches from that import remain unpublished. Keep the projector free of external side effects. A failed transaction cannot rewind a stream or undo a network call. Reopen the file or obtain a fresh stream before retrying.

## Choose limits

Each limit must be positive. The example permits 16 MiB of input, 100,000 record rows and 500,000 cells. All three limits apply together.

| Limit | What counts |
| --- | --- |
| `MaxBytes` | The entire IPC file length. For a stream, all consumed framing, schema, metadata, bodies and the end marker if present. A clean end between complete stream messages is accepted. |
| `MaxRows` | Record rows across all batches. Dictionary entries are accounted for separately as cells. |
| `MaxCells` | Rows times columns for every record batch, including nulls and columns ignored by the projector. Each dictionary entry also counts, including replacements and deltas. |

For example, two batches of 1,000 rows with four columns and a dictionary of 100 entries use 2,000 rows and 8,100 cells. Appending a dictionary delta of 20 entries brings the cell total to 8,120.

A limit violation raises `InvalidDataException`. Size limits control encoded input and decoded counts. Allow additional memory for decoded values, dictionary storage, staged rows and indexes. Choose a lower row limit when the projector constructs large objects.

For inspection without a transaction, pass the same limits between the source and cancellation token to `ArrowIpc.ReadBatchesAsync`, `ReadFileBatchesAsync`, `ReadStreamAsync` or `ReadFileAsync`. Each enumeration starts fresh accounting. An enumerator can yield earlier batches before a later failure. Use the transactional import when the entire input must succeed together.

## Import allocations

`ArrowImportBenchmarks` reads the same bounded IPC stream into a fresh in-memory table on each invocation. Each input row contains a 32-bit sequence and a 64-bit reading. Setup checks the rows and committed version for both paths.

| Rows | Row dictionaries and `InsertFromAsync` | Direct batch projection |
| ---: | ---: | ---: |
| 128 | 51.86 KiB | 22.41 KiB |
| 4,096 | 1,586.54 KiB | 657.95 KiB |

These managed allocations per operation come from an in-process BenchmarkDotNet run on Windows x64 with .NET 10, two warmups and eight measured iterations. The measurement includes decoding and insertion. Durable storage, file I/O and custom projector allocations can change the result.
