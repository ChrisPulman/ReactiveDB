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

The managed reader supports uncompressed, zlib, Snappy, LZ4 and Zstandard compression, direct and dictionary text, byte runs, bit-packed presence and Boolean streams, RLEv1 integers and all four RLEv2 modes. Zstandard decoding uses the managed `ZstdSharp.Port` dependency. Index streams are skipped. Reads decode all fields. Predicate pushdown, column projection, encrypted data, LZO, SQL table scans and ORC output remain unsupported.

An encoded stripe and the combined expanded column streams in a stripe each have a 64 MiB limit. For a smaller device, pass a lower byte limit as the second argument of `OrcFile.ReadAsync(input, maximumDecodedStripeBytes, token)`. This limit resets at every stripe and excludes indexes and metadata. It applies to all supported compression codecs and uncompressed data.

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

## Metadata benchmark

`OrcCompressionBenchmarks` reads a footer containing sparse histogram counters. Fixture construction is outside the measurement. The benchmark checks the schema before measuring 16 reads per invocation, with 16 KiB compression blocks. These Windows x64 .NET 10 in-process results use three warmups and six measurement iterations.

| Codec | 4 KiB counters | 64 KiB counters | Allocation at 64 KiB |
| --- | ---: | ---: | ---: |
| LZ4 | 1.31 µs | 59.54 µs | 308 KB |
| Snappy | 1.67 µs | 65.40 µs | 372 KB |
| zlib | 4.12 µs | 82.01 µs | 326 KB |
| Zstandard | 1.79 µs | 68.10 µs | 308 KB |

The LZ4 and Snappy readers expand repeated bytes with a span fill and longer patterns by copying the available prefix. The earlier byte loop took 156.47 µs for LZ4 and 108.68 µs for Snappy on the 64 KiB case. The workload emphasizes repeated data and excludes row materialization and disk I/O.
