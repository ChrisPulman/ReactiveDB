# Arrow IPC compression

`ArrowIpc.WriteZstdStreamAsync` and `ArrowIpc.WriteZstdFileAsync` write row dictionaries with Zstd-compressed Arrow IPC buffers. `ArrowIpc.WriteLz4StreamAsync` and `ArrowIpc.WriteLz4FileAsync` provide the same overloads with LZ4 frame compression. Each method accepts rows, an ordered schema, a destination and a cancellation token. Another overload accepts decimal metadata between the schema and destination. To export an existing `ArrowManagedBatch` or a slice, pass the batch, destination and cancellation token directly. This preserves the logical field metadata without rebuilding row dictionaries. The writers return the number of rows written and leave the destination open.

The following complete console example writes and reads sensor measurements in both IPC framings. Reference the ReactiveDB project or package from the console application.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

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

await using var stream = new MemoryStream();
await using var file = new MemoryStream();
await using var decimalStream = new MemoryStream();
await using var decimalFile = new MemoryStream();

await ArrowIpc.WriteZstdStreamAsync(Readings(false), schema, stream, CancellationToken.None);
await ArrowIpc.WriteZstdFileAsync(Readings(false), schema, file, CancellationToken.None);
await ArrowIpc.WriteZstdStreamAsync(Readings(true), decimalSchema, decimalTypes, decimalStream, CancellationToken.None);
await ArrowIpc.WriteZstdFileAsync(Readings(true), decimalSchema, decimalTypes, decimalFile, CancellationToken.None);

var limits = new ArrowReadLimits(16 * 1024 * 1024, 10_000, 30_000, maxDecodedBytes: 32 * 1024 * 1024);
stream.Position = 0;
await foreach (var row in ArrowIpc.ReadStreamAsync(stream, limits, CancellationToken.None))
{
    Console.WriteLine($"{row["sensor"]} {row["temperature"]}");
}

decimalFile.Position = 0;
await foreach (var row in ArrowIpc.ReadFileAsync(decimalFile, limits, CancellationToken.None))
{
    Console.WriteLine($"{row["sensor"]} {row["calibration"]}");
}

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Readings(bool includeCalibration)
{
    await Task.Yield();
    var first = new Dictionary<string, object?>
    {
        ["sensor"] = "boiler-1",
        ["temperature"] = 72.5,
    };
    var second = new Dictionary<string, object?>
    {
        ["sensor"] = "boiler-2",
        ["temperature"] = 68.25,
    };
    if (includeCalibration)
    {
        first["calibration"] = ArrowDecimalValue.FromDecimal(0.10m);
        second["calibration"] = ArrowDecimalValue.FromDecimal(-0.05m);
    }

    yield return first;
    yield return second;
}
```

The existing row and managed batch readers detect Zstd and LZ4 frame compression automatically for stream and file input. No decompression option is needed. The stream readers accept readable streams and file readers require readable, seekable streams. LZ4 readers support linked and independent blocks, optional block and content checksums, and content size. External dictionary IDs are unsupported. LZ4 writers use independent blocks of up to 4 MiB and include a content checksum. A compressed batch can contain individual buffers stored without compression when compression would not help. These use the Arrow `-1` uncompressed-length marker and are decoded automatically.

The reader rejects compressed batches whose decoded buffers total more than 256 MiB. `ArrowReadLimits` accepts an optional fourth constructor argument named `maxDecodedBytes` for an additional cumulative limit across an enumeration. It counts decoded bytes from compressed record and dictionary batches, including buffers stored raw with the `-1` marker. Uncompressed batches do not count toward this decoded-byte budget. The existing encoded-byte, row and cell limits remain separate. Exceeding a configured limit raises `InvalidDataException`.
