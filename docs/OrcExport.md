# Writing ORC files

`ReactiveDB.Orc` writes a flat, explicitly declared schema and an asynchronous sequence of rows with `OrcFile.WriteAsync`. Install the package and import `ReactiveDB`. The destination must be writable and positioned at the start of a fresh file or stream. It need not be seekable and remains caller-owned.

[Round-trip a telemetry file](OrcInterchange.md#round-trip-a-telemetry-file) shows how to declare the columns, write the rows and read the resulting stream.

The overload `WriteAsync(destination, columns, rows, cancellationToken)` uses 256 rows per stripe. The overload `WriteAsync(destination, columns, rows)` also omits cancellation. The explicit `stripeRows` overload in the example accepts 1 through 1,000,000 rows per stripe. Empty input produces an empty ORC file with the supplied schema.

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

The output uses ORC 0.12, uncompressed DIRECT encoding, and no indexes. Export currently supports the flat kinds in the table, not nested ORC types or compressed output. Validate interoperability with the readers and features required by your application. For supported reading, projection, value mappings and reader limits, see [Reading ORC data](OrcInterchange.md).
