# Writing ORC files

`ReactiveDB.Orc` writes a flat, explicitly declared schema and an asynchronous sequence of rows with `OrcFile.WriteAsync`. Install the package and import `ReactiveDB`. The destination must be writable and positioned at the start of a fresh file or stream. It need not be seekable and remains caller-owned.

[Round-trip a telemetry file](OrcInterchange.md#round-trip-a-telemetry-file) shows how to declare the columns, write the rows and read the resulting stream.

The overload `WriteAsync(destination, columns, rows, cancellationToken)` uses uncompressed output and 256 rows per stripe. The overload `WriteAsync(destination, columns, rows)` also omits cancellation. The explicit `stripeRows` overload in the example accepts 1 through 1,000,000 rows per stripe and also writes uncompressed output. Empty input produces an empty ORC file with the supplied schema.

## Compression

Use `OrcWriteOptions` to select a codec and set compression block and stripe sizes:

```csharp
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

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

Each input row in this example contains a `long` followed by a `double`, with null accepted for either value. The destination remains open after writing. Pass a fresh, writable stream and await completion before using the output.

`Compression` supports `None`, `Zlib`, `Snappy`, `Lzo`, `Lz4` and `Zstandard`; its default is `None`. `BlockSize` is measured in bytes and must be from 1,024 through 4,194,304 inclusive; it defaults to 262,144. It sets the compression block limit, not the stripe row count or decoded-stripe budget. `StripeRows` defaults to 256 and must be from 1 through 1,000,000 inclusive. The writer can reduce the effective row count to respect its per-stripe cell limit.

Null options raise `ArgumentNullException`; an unsupported codec or out-of-range block or stripe size raises `ArgumentOutOfRangeException` when the operation is created. These settings are validated even for empty input. Compression does not change the supported flat schema or the stream ownership and partial-output behavior described below.

The 256-row default keeps allocations low for small telemetry exports. In a local .NET 10 BenchmarkDotNet run, writing 8,192 four-column rows to a reused memory stream took 668 µs and allocated 92 KiB at 256 rows per stripe. At 4,096 rows per stripe it took 679 µs and allocated 260 KiB. The measurements exclude disk I/O. Larger stripes can reduce the number of destination writes.

## Schema and values

Supply 1 through 1,024 columns, each with a nonblank name of at most 4,096 UTF-8 bytes containing no NUL. Names must be unique under ordinal comparison. The writer captures the schema before writing. Each row must be a non-null array with exactly one entry per column in schema order. A null cell is allowed in every column. Non-null values must have the exact CLR type listed below. The writer does not perform implicit conversions.

| `OrcColumnKind` | CLR value |
| --- | --- |
| `Boolean` | `bool` |
| `Byte`, `Short`, `Int`, `Long` | `sbyte`, `short`, `int`, `long` respectively |
| `Float`, `Double` | `float`, `double` respectively |
| `String` | `string`, encoded as strict UTF-8 |
| `Binary` | `byte[]` |
| `Date` | `DateOnly` |
| `Decimal` | `OrcDecimal` |
| `Timestamp`, `TimestampInstant` | `OrcTimestamp` |

For a decimal column, set `Precision` and `Scale` on `OrcColumn` as needed. Defaults are 38 and 0. Precision must be 1 through 38 and scale must be between zero and precision. An `OrcDecimal` carries an integer coefficient and scale, representing coefficient × 10 to the negative scale. The value must have exactly the declared scale and fit the declared precision. It is not rounded or rescaled.

An `OrcTimestamp` carries encoded seconds since the ORC 2015 epoch and a fractional nanosecond count from 0 through 999,999,999. For `Timestamp`, set `IsInstant` to false and `WriterTimeZone` to `"UTC"`. For `TimestampInstant`, set `IsInstant` to true and the writer zone to null. The writer does not implicitly convert local times or infer a zone.

Preserve the encoded seconds when copying timestamps between ORC files. Fractional timestamps before 1970 need particular care. In a UTC interoperability check, Apache ORC Java 2.2.0 wrote `1969-12-31 23:59:57.123456789` as `(-1420070402, 123456789)` and read those same fields from ReactiveDB as the original time. Adding the fields directly to the 2015 epoch would produce a time one second later. The Java writer also encoded the same fraction at 23:59:59 and 00:00:00 across the Unix epoch identically. If those instants must be distinct across readers, store a separate integer epoch value with an explicit unit.

## Streaming, limits and errors

The writer encodes rows as they arrive. It reduces the requested stripe size when needed to stay within 16 million cells per stripe. The file directory retains one entry per stripe, up to one million stripes. Encoded streams, including temporary presence bits, and the stripe footer share a 64 MiB budget. Reduce the row count per stripe if this budget is exceeded. A row array and its binary values are consumed before the source advances, so a producer may reuse them after its next iteration begins. The schema is captured independently of subsequent caller changes.

Null required arguments raise `ArgumentNullException`. Invalid schema and destination arguments raise `ArgumentException` or a subtype, and numeric bounds raise `ArgumentOutOfRangeException`. A null row, incorrect width, wrong CLR type or invalid scalar value raises `InvalidDataException`. Cancellation is passed to enumeration and output. A token canceled before the operation starts writes nothing. Later cancellation, invalid input or an output failure can leave a partial destination. Discard it unless the write completes successfully. The writer does not roll back bytes already written.

## Calendar and interoperability

The footer explicitly declares the proleptic Gregorian calendar used by .NET. This matters for dates before the Gregorian reform. Without that marker, a reader assuming a Julian/Gregorian cutover can display a different date.

Apache ORC Java 2.3.1 read files written with every supported compression setting. The check used two stripes, a null row, a UTF-8 string spanning several blocks, binary values, a negative decimal, an encoded fractional timestamp and dates in 1500 and 1501. With the Java process set to UTC, the first date was `1500-01-01` in each file. To inspect another export, run the following command with the Apache ORC tools JAR.

```sh
java -Duser.timezone=UTC -jar orc-tools-2.3.1-uber.jar data export.orc
```

For the reverse direction, `OrcApacheInteropTests` embeds an Apache ORC Java 2.3.1 file with zlib compression, row indexes and the schema `struct<sensor:bigint,site:string,active:boolean,samples:array<int>,day:date>`. It exercises a list with a null child, an empty list, a null list and a historical date. The test runs without a Java installation.

The output uses ORC 0.12, DIRECT encoding, and no indexes. Export supports the flat kinds in the table, not nested ORC types. Validate interoperability with the readers and features required by your application. For supported reading, projection, value mappings and reader limits, see [Reading ORC data](OrcInterchange.md).
