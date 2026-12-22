# Reading ORC data

Install `ReactiveDB.Orc` and import `ReactiveDB`. Use [the asynchronous example](OptionalFileReaders.md#read-an-orc-file) to scan records, or call `OrcFile.ReadMetadata(ReadOnlySpan<byte>)` on a complete file already in memory to inspect its schema, stripe directory and row count. Metadata inspection does not validate column payloads.

## Reading a stream

`OrcFile.ReadAsync(stream, cancellationToken)` returns an `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`. The reader seeks from file offset zero and leaves the stream open. Give the enumerator exclusive access to the stream position. For non-seekable input, first copy the file to a seekable store with an application-defined size limit.

The reader loads the tail and decodes one stripe at a time. It creates each top-level dictionary on demand in file order. Stopping early avoids loading later stripes. A corrupt later stripe can fail after earlier rows have been delivered. Stage results before committing if an import must be atomic.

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

The reader supports uncompressed and zlib stripes, direct and dictionary text, byte runs, bit-packed presence and Boolean streams, RLEv1 integers and all four RLEv2 modes. Index streams are skipped. Reads decode all fields. Predicate pushdown, column projection, encrypted data, Snappy, LZO, LZ4, Zstandard, SQL table scans and ORC output remain unsupported.

An encoded stripe and the combined expanded column streams in a stripe each have a 64 MiB limit. For a smaller device, pass a lower byte limit as the second argument of `OrcFile.ReadAsync(input, maximumDecodedStripeBytes, token)`. This limit resets at every stripe and excludes indexes and metadata. It applies to both uncompressed and zlib data.

The reader permits up to 1,000,000 rows per stripe, 1,000,000 values per column, 16,000,000 decoded column positions per stripe and 64 nesting levels. These are format limits in this implementation. Memory use includes decoded columns, nested objects and any rows retained by the caller.
