# Reading ORC data

Install `ReactiveDB.Orc` and import `ReactiveDB`. Use [the asynchronous example](OptionalFileReaders.md#read-an-orc-file) to scan records. To inspect a schema, stripe directory and row count, call `OrcFile.ReadMetadata(ReadOnlySpan<byte>)` on a complete in-memory file or await `OrcFile.ReadMetadataAsync(stream[, cancellationToken])` on a seekable stream. Both return `OrcMetadata`. Metadata inspection does not validate column payloads.

## Reading a stream

`OrcFile.ReadAsync(stream, cancellationToken)` returns an `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`. The reader seeks from file offset zero and leaves the stream open. Give the enumerator exclusive access to the stream position. For non-seekable input, first copy the file to a seekable store with an application-defined size limit.

Integer and byte streams reject declared counts beyond their encoded expansion capacity before allocating value buffers. Numeric columns allocate their boxed output after decoding the underlying values.

The reader loads the tail and decodes one stripe at a time. It creates each top-level dictionary on demand. With no projection, fields are in file order. Stopping early avoids loading later stripes. A corrupt later stripe can fail after earlier rows have been delivered. Stage results before committing if an import must be atomic.

Use [`OrcReadOptions`](OptionalFileReaders.md#project-an-orc-page) to select columns and a window of rows.

When both `Columns` and `FieldPaths` are null, all top-level fields are selected. An empty collection returns an empty dictionary for each row in the window. Entries in `Columns` must be unique top-level field names and match exactly using ordinal comparison. Projected fields appear in the requested order. Selecting a top-level complex field retains all of its descendants.

`Offset` is a `long` row count to skip and defaults to zero. `Limit` is a nullable `long` maximum number of rows to return. A null value means no limit. Both values must be non-negative. The reader skips whole stripes outside the window and does not read unrequested column payloads. Adjacent selected payload ranges are coalesced. It validates stripe descriptors for touched stripes, but decodes selected columns fully for stripes at the edges of the window, even when only some of their rows are returned.

Field names are copied when you call `ReadAsync`. A duplicate or null requested name raises `ArgumentException`. Unknown names raise `KeyNotFoundException` on enumeration, even for a zero limit. Dots in names are literal. A projected read cannot establish the integrity of skipped payloads.

## Nested field projection

Set `FieldPaths` to select fields inside complex values. It is mutually exclusive with `Columns`, including when either collection is empty. Each path is a nonempty sequence of literal, case-sensitive field names. Dots and empty strings are part of a name and are not separators. A one-segment path selects the whole named subtree. Paths can share prefixes, and fields at each struct level appear in the order first requested.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class OrcNestedProjectionExample
{
    public static async Task PrintAsync(Stream input, CancellationToken token)
    {
        var options = new OrcReadOptions
        {
            FieldPaths = [["device", "name"], ["device", "status"], ["id"]],
            Offset = 10,
            Limit = 100
        };

        await foreach (var row in OrcFile.ReadAsync(input, options, token))
        {
            if (row["device"] is IReadOnlyDictionary<string, object?> device)
            {
                Console.WriteLine($"{row["id"]}: {device["name"]}, {device["status"]}");
            }
        }
    }
}
```

The example expects an `id` field and a `device` struct containing `name` and `status`. Its output dictionaries contain `device` then `id`, and the selected device members appear in their requested order. The same options work with `ReadBatchesAsync`. Batch `FieldNames` describes the selected top-level fields, and nested values use the same projected shapes as rows.

Paths traverse list elements and map values implicitly. Map keys are retained in full. Structs inside these collections are projected using the same rules as other structs. A union can be selected as a whole, but a path cannot descend into it. An empty outer `FieldPaths` collection projects no fields while preserving the selected row count.

Both levels of the requested paths are copied when `ReadAsync` or `ReadBatchesAsync` is called. A null or empty path, a null segment, more than 64 segments, a duplicate path, or selecting both a whole subtree and one of its descendants raises `ArgumentException` at that call. A missing field or a path that descends into a scalar or union raises `KeyNotFoundException` during enumeration, even when `Limit` is zero. Traversing a struct with duplicate physical field names raises `FormatException`.

Nested projection skips unselected physical streams. The same row window, decoded-stripe budget and cancellation behavior apply to row and batch reads. Selected streams on window-edge stripes are still decoded fully. A projected read does not validate skipped payloads.
## Reading column batches

`OrcFile.ReadBatchesAsync(stream[, cancellationToken])` returns an asynchronous sequence of `OrcBatch` values. Use `ReadBatchesAsync(stream, options, cancellationToken)` to apply the same `OrcReadOptions` projection, row window and decoded-stripe limit as the row reader. The input must be seekable and remains caller-owned. As with row enumeration, give the operation exclusive access to the stream position.

Each nonempty stripe intersection with the requested row window produces one batch. `RowCount` is the number of rows in the batch, and `Offset` is the absolute, zero-based row position in the file. `FieldNames` contains the selected top-level field names in projection order. `GetColumn(ordinal)` returns a `ReadOnlyMemory<object?>` containing the corresponding values for just those rows, with the same value mappings and nulls as the row reader. Ordinals are zero-based and out-of-range ordinals throw. An empty column projection still produces batches with row counts and offsets but no columns. A zero limit or a window outside the file produces no batches.

```csharp
using ReactiveDB;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Examples;

public static class OrcBatchExample
{
    public static async Task PrintAsync(Stream input, CancellationToken token)
    {
        OrcMetadata metadata = await OrcFile.ReadMetadataAsync(input, token);
        Console.WriteLine($"Rows: {metadata.RowCount}, stripes: {metadata.Stripes.Count}");

        var options = new OrcReadOptions
        {
            Columns = ["device_id", "reading"],
            Offset = 10,
            Limit = 100
        };
        await foreach (OrcBatch batch in OrcFile.ReadBatchesAsync(input, options, token))
        {
            Console.WriteLine($"First column: {batch.FieldNames[0]}");
            for (var row = 0; row < batch.RowCount; row++)
            {
                Console.WriteLine($"{batch.Offset + (ulong)row}: {batch.GetColumn(0).Span[row]}, {batch.GetColumn(1).Span[row]}");
            }
        }
    }
}
```

The example expects those two fields in the file. Each returned memory slice retains its full decoded stripe column array, even when the row window includes only part of that stripe. Retaining a batch or column slice can therefore keep more memory alive than its visible row count suggests. Selected columns on window-edge stripes are decoded fully, and the existing stripe limits still apply. Later stripe errors may occur after earlier batches have been delivered; stop early to avoid loading later stripes, or stage results if the operation must be atomic.

### Projection benchmark

`OrcProjectionBenchmarks` compares the same 4,096 telemetry rows with 32 LONG fields in a seekable memory stream. It checks every field in the full scan and the identifier in the projected scan before measurement.

| Selection | Mean time | Allocated per scan |
| --- | ---: | ---: |
| All 32 fields | 4.800 ms | 9.99 MB |
| Identifier only | 0.239 ms | 1.08 MB |

This Windows x64 .NET 10 in-process BenchmarkDotNet run used three warmups and six measured iterations. Disk latency, compression and the placement of selected streams can change these results.

## Values

Field names use ordinal comparison. A missing value in a nullable column appears as a key with a null value.

| ORC type | Returned value |
| --- | --- |
| BOOLEAN, BYTE, SHORT, INT, LONG | `bool`, `sbyte`, `short`, `int`, `long` |
| FLOAT, DOUBLE | `float`, `double` |
| STRING, VARCHAR, CHAR | Strict UTF-8 decoded to `string` |
| BINARY | `byte[]` |
| DATE | `DateOnly` within the .NET date range |
| DECIMAL | `OrcDecimal` with a signed `BigInteger` coefficient and an integer scale. Multiply the coefficient by ten raised to the negative scale. |
| TIMESTAMP, TIMESTAMP_INSTANT | `OrcTimestamp` with encoded seconds relative to 2015, nanoseconds and an instant flag. Local timestamps retain the optional stripe writer time zone. Instant timestamps use UTC and have no writer zone. |
| STRUCT | Dictionary keyed by field name |
| LIST | `object?[]` in element order |
| MAP | Dictionary with non-null keys. Duplicate keys under .NET equality are rejected. |
| UNION | `OrcUnion` with a zero-based tag and the selected value |

The reader preserves timestamp components without converting them to the machine's local time. Resolve the writer zone when interpreting a local timestamp. Converting directly to .NET ticks can discard sub-tick precision.

## Encodings and limits

The managed reader supports uncompressed, zlib, Snappy, LZO, LZ4 and Zstandard compression, direct and dictionary text, byte runs, bit-packed presence and Boolean streams, RLEv1 integers and all four RLEv2 modes. Zstandard decoding uses the managed `ZstdSharp.Port` dependency. Index streams are skipped. Predicate pushdown, encrypted data and SQL table scans remain unsupported.

An encoded stripe and the combined expanded selected column streams in a stripe each have a 64 MiB limit. For a smaller device, set `MaximumDecodedStripeBytes` as above, or pass a lower byte limit as the second argument of `OrcFile.ReadAsync(input, maximumDecodedStripeBytes, token)`. The decoded byte limit resets at every selected stripe and excludes indexes and metadata. It applies to all supported compression codecs and uncompressed data, including the full selected columns decoded on window edge stripes.

The reader permits up to 1,000,000 rows per stripe, 1,000,000 values per column, 16,000,000 decoded column positions per stripe and 64 nesting levels. These are format limits in this implementation. Memory use includes decoded columns, nested objects and any rows retained by the caller.

## Independent files

The optional verification script reads four files from the [Apache ORC example corpus](https://github.com/apache/orc/tree/b16842897e23167e63bd52f87b5297ca05739e69/examples). Use the linked revision and pass the local examples directory to the script. It reads files in place and requires no external ORC runtime.

```sh
dotnet run --file scripts/VerifyOrcExamples.cs -c Release -- /path/to/orc/examples
```

| File | Check |
| --- | --- |
| `TestOrcFile.testSnappy.orc` | 10,000 rows and no null cells |
| `nulls-at-end-snappy.orc` | 70,000 rows and 220,000 null cells |
| `TestVectorOrcFile.testLz4.orc` and `TestVectorOrcFile.testZstd.0.12.orc` | 10,000 rows per file with all three values compared in each row |

The vector files have different stripe boundaries. Comparison follows logical row order across those boundaries. The Snappy checks count rows and null cells. The test suite separately checks individual decoded values, mixed chunks, truncated data and expansion limits.

## LZO compression

The reader recognizes compression kind 3 automatically in the postscript. Both metadata and selected data streams can mix original chunks and raw LZO1X chunks. A match can refer only to bytes already decoded in the same chunk. The decoder checks the declared block limit and remaining decoded budget before each copy. An invalid distance, missing end marker or truncated payload raises `FormatException`. Standalone lzop archives and LZO export are outside this reader.

`OrcLzoApacheTests` checks a 512-row file generated by Apache ORC Java 2.2.0 with a 4 KiB compression buffer. It verifies nullable Unicode device names and integer readings without requiring Java at test time. The same reader was checked against a separately generated 32,768-row file on .NET 10 and .NET 11.

`OrcLzoBenchmarks` compares an overlapping one-byte match with equivalent original chunks. For a 32 KiB repeated field name, the local .NET 10 Windows x64 run averaged 32.94 µs for LZO and 31.31 µs for original chunks. Both paths allocated 227.42 KiB per metadata read including protobuf parsing and string creation. These synthetic timings exclude disk I/O and data stripes.

## Metadata benchmark

`OrcCompressionBenchmarks` reads a footer containing sparse histogram counters. Fixture construction is outside the measurement. The benchmark checks the schema before measuring 16 reads per invocation, with 16 KiB compression blocks. These Windows x64 .NET 10 in-process results use three warmups and six measurement iterations.

| Codec | 4 KiB counters | 64 KiB counters | Allocation at 64 KiB |
| --- | ---: | ---: | ---: |
| LZ4 | 1.31 µs | 59.54 µs | 308 KB |
| Snappy | 1.67 µs | 65.40 µs | 372 KB |
| zlib | 4.12 µs | 82.01 µs | 326 KB |
| Zstandard | 1.79 µs | 68.10 µs | 308 KB |

The LZ4 and Snappy readers expand repeated bytes with a span fill and longer patterns by copying the available prefix. The earlier byte loop took 156.47 µs for LZ4 and 108.68 µs for Snappy on the 64 KiB case. The workload emphasizes repeated data and excludes row materialization and disk I/O.

## Round-trip a telemetry file

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class OrcExportExample
{
    public static async Task RoundTripAsync(CancellationToken token)
    {
        OrcColumn[] columns =
        [
            new("device_id", OrcColumnKind.Long),
            new("label", OrcColumnKind.String),
            new("amount", OrcColumnKind.Decimal) { Precision = 8, Scale = 2 },
            new("day", OrcColumnKind.Date),
            new("recorded", OrcColumnKind.Timestamp)
        ];

        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, Rows(), 4096, token);
        stream.Position = 0;
        await foreach (var row in OrcFile.ReadAsync(stream, token))
        {
            Console.WriteLine($"{row["device_id"]}: {row["label"]}");
        }
    }

    private static async IAsyncEnumerable<object?[]> Rows()
    {
        await Task.CompletedTask;
        yield return new object?[]
        {
            7L, "sensor", new OrcDecimal(new BigInteger(1234), 2),
            new DateOnly(2026, 1, 15), new OrcTimestamp(0, 123000000, false, "UTC")
        };
    }
}
```

For the schema, stream ownership and stripe limits for export, see [Writing ORC files](OrcExport.md).

## Write a compressed telemetry stream

This example accepts rows containing a long device identifier and a double reading. It leaves the destination open. See [compression settings](OrcExport.md#compression) for the supported codecs and limits.

```csharp
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class CompressedOrcExample
{
    public static Task WriteAsync(Stream destination, IAsyncEnumerable<object?[]> rows, CancellationToken token)
    {
        OrcColumn[] columns =
        [
            new("device_id", OrcColumnKind.Long),
            new("reading", OrcColumnKind.Double)
        ];
        var options = new OrcWriteOptions
        {
            Compression = OrcCompression.Zstandard,
            BlockSize = 64 * 1024,
            StripeRows = 4096
        };
        return OrcFile.WriteAsync(destination, columns, rows, options, token);
    }
}
```

## Export nested telemetry

This example uses the `ReactiveDB.Orc` package. It writes a nullable list
and a tagged union, rewinds the stream and reads each device identifier.
See [nested schemas and limits](OrcExport.md#nested-telemetry).

```csharp
using ReactiveDB;

namespace Examples;

public static class NestedOrcExample
{
    public static async Task RoundTripAsync(CancellationToken token)
    {
        OrcColumn[] columns =
        [
            new("device", OrcColumnKind.String),
            new("samples", OrcColumnKind.List)
            {
                Children = [new("reading", OrcColumnKind.Double)],
            },
            new("status", OrcColumnKind.Union)
            {
                Children = [new("code", OrcColumnKind.Int), new("message", OrcColumnKind.String)],
            },
        ];

        object?[][] rows =
        [
            ["A", new object?[] { 21.5, null, 22.0 }, new OrcUnion(0, 200)],
            ["B", Array.Empty<object?>(), new OrcUnion(1, "offline")],
            ["C", null, new OrcUnion(1, null)],
        ];

        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), token);
        output.Position = 0;
        await foreach (var row in OrcFile.ReadAsync(output, token))
        {
            Console.WriteLine(row["device"]);
        }
    }
}
```
