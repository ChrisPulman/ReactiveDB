# Writing Arrow dictionaries

Use `ArrowIpc.WriteDictionaryStreamAsync` for Arrow IPC streams and `ArrowIpc.WriteDictionaryFileAsync` for Arrow IPC files. Both methods accept rows, an ordered schema, an encoding, a destination and a cancellation token. An overload for decimal fields accepts `decimalTypes` between the schema and encoding. Another overload accepts an `ArrowManagedBatch`, encoding, destination and token.

The following complete console example writes sensor rows in both formats, includes a decimal field and exports a managed batch. Reference the ReactiveDB project or package from the console application.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var token = CancellationToken.None;
var schema = new Dictionary<string, Type>
{
    ["sensor"] = typeof(string),
    ["temperature"] = typeof(double),
};
var decimalSchema = new Dictionary<string, Type>(schema)
{
    ["calibration"] = typeof(ArrowDecimalValue),
};
var decimalTypes = new Dictionary<string, ArrowDecimalType>
{
    ["calibration"] = new ArrowDecimalType(8, 2),
};
string[] dictionaryColumns = ["sensor"];
var encoding = new ArrowDictionaryEncoding(
    dictionaryColumns,
    maxEntriesPerColumn: 1024,
    compression: ArrowIpcCompression.Lz4);

await using var stream = new MemoryStream();
await using var file = new MemoryStream();
await using var decimalStream = new MemoryStream();
await using var decimalFile = new MemoryStream();
await ArrowIpc.WriteDictionaryStreamAsync(Readings(), schema, encoding, stream, token);
await ArrowIpc.WriteDictionaryFileAsync(Readings(), schema, encoding, file, token);
await ArrowIpc.WriteDictionaryStreamAsync(Readings(true), decimalSchema, decimalTypes, encoding, decimalStream, token);
await ArrowIpc.WriteDictionaryFileAsync(Readings(true), decimalSchema, decimalTypes, encoding, decimalFile, token);

stream.Position = 0;
await foreach (var batch in ArrowIpc.ReadBatchesAsync(stream, token))
{
    await using var batchStream = new MemoryStream();
    await using var batchFile = new MemoryStream();
    await ArrowIpc.WriteDictionaryStreamAsync(batch, encoding, batchStream, token);
    await ArrowIpc.WriteDictionaryFileAsync(batch, encoding, batchFile, token);
    Console.WriteLine($"Exported {batch.Length} sensor readings");
}

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Readings(bool includeCalibration = false)
{
    await Task.Yield();
    foreach (var (sensor, temperature, calibration) in new[]
    {
        ("boiler-1", 72.5, 0.10m),
        ("boiler-2", 68.25, -0.05m),
        ("boiler-1", 71.0, 0.10m),
    })
    {
        var row = new Dictionary<string, object?>
        {
            ["sensor"] = sensor,
            ["temperature"] = temperature,
        };
        if (includeCalibration)
        {
            row["calibration"] = ArrowDecimalValue.FromDecimal(calibration);
        }

        yield return row;
    }
}
```

For a schema without decimal fields, omit `decimalTypes` and call `WriteDictionaryStreamAsync(rows, schema, encoding, destination, token)` or `WriteDictionaryFileAsync(rows, schema, encoding, destination, token)`. The managed batch overload takes `(batch, encoding, destination, token)`.

## Encoding and limits

Use `new ArrowDictionaryEncoding(columns)` for up to 65,536 entries per column and no compression. Constructor overloads accept a custom limit, a compression mode or both in that order. Selected columns can use supported flat types. Column names are matched exactly using ordinal comparison. The caller retains ownership of the destination stream. Compression can be `None`, `Lz4` or `Zstandard`.

The maximum number of entries per column must be between 1 and 16,777,216 inclusive. The configured maximum determines the signed index width. A maximum of 128 or less uses 8-bit indices, a maximum of 32,768 or less uses 16-bit indices, and a larger maximum uses 32-bit indices.

Values enter each column dictionary in first-occurrence order. Null values use null indices. Later batches add new values with dictionary deltas. Earlier indices keep their original meanings. The entry budget applies separately to each selected column across the output. If a record batch would exceed its column budget, the writer raises `InvalidDataException` before emitting that record batch. Earlier output may already have been written, so the destination can contain partial output after failure.
