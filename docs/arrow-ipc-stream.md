# Arrow IPC stream reader

`ArrowIpc.ReadStreamAsync(Stream, CancellationToken)` reads rows from the [Apache Arrow IPC streaming format](https://arrow.apache.org/docs/format/Columnar.html#ipc-streaming-format). It is a bounded, pure managed reader for one subset of the format. It supports Native AOT and trimming, generates no code at runtime and has no native dependencies.

```csharp
using ReactiveDB;

await using var input = File.OpenRead("batches.arrows");
await foreach (var row in ArrowIpc.ReadStreamAsync(input, CancellationToken.None))
{
    Console.WriteLine(row["id"]);
}
```

The stream must be readable. The reader does not need to seek. It consumes messages sequentially, changes the stream position and leaves the stream open. Argument validation happens at the call site. Reading starts during enumeration. Cancellation is checked before each message and before each row. Early disposal stops reading without closing the stream.

## Supported subset

| Arrow element | Support |
| --- | --- |
| Framing | Encapsulated messages with the `0xFFFFFFFF` continuation marker, 8-byte padded metadata and an optional `0xFFFFFFFF 0x00000000` end-of-stream marker. A clean end at a message boundary is also accepted. |
| Metadata versions | V4 and V5. |
| Messages | One `Schema` followed by any number of `RecordBatch` messages, including empty batches. |
| Fields | Top-level nullable and non-nullable fields. |
| `Int` | Signed and unsigned 8, 16, 32 and 64-bit values map to `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long` and `ulong`. |
| `FloatingPoint` | HALF, SINGLE and DOUBLE map to `System.Half`, `float` and `double`, matching Parquet FLOAT16, FLOAT and DOUBLE. Each value is read from its little-endian IEEE 754 bits, so signed zeros, subnormals, finite extremes, infinities and NaN payloads are preserved. An absent precision is the FlatBuffers default, HALF. |
| `Bool` | Bit-packed values map to `bool`. Boolean bits are independent of validity bits. |
| `Utf8` | 32-bit offsets with strict UTF-8 decoding map to `string`. |

Each row is a dictionary keyed by top-level field name in schema order. A null validity bit produces `null` regardless of the payload bytes. An absent field name becomes the empty string.

## Validation and limits

All metadata comes from FlatBuffers, and every offset, vtable, vector, string and inline field is checked against the metadata buffer before it is read. Message order, header types, schema endianness and field types are validated before each body allocation.

| Limit | Value |
| --- | --- |
| Metadata per message | 16 MiB, a multiple of 8 bytes |
| Body per message | 256 MiB |
| Rows per record batch | 16,777,216 |
| Top-level fields | 65,536 |

Record batches must contain one field node per field and the exact number of buffers for each field layout. Node lengths must equal the batch length. Null counts must be within range and must match the counted validity bitmap. A non-nullable field cannot declare nulls. Buffer offsets must be 8-byte aligned and lie within the message body. A validity buffer may be empty only when the null count is zero. A FloatingPoint type table must be present with precision HALF, SINGLE or DOUBLE. Value buffers must cover every row at the declared width. String offsets must be nonnegative, monotonic and within the value buffer. Nonzero first offsets are allowed.

Malformed framing, metadata and buffers raise `FormatException`, including streams that end inside a message or before the schema. Valid Arrow features outside the subset raise `NotSupportedException` with a message naming the feature.

## Explicit gaps

These Chapter 18 requirements remain outside this reader and raise `NotSupportedException` where they are detected:

- The Arrow IPC file format (`ARROW1` magic, footer and block validation). Supply the stream format instead.
- Dictionary-encoded fields and `DictionaryBatch` messages, including replacement and delta semantics.
- Body compression (LZ4 frame and ZSTD).
- Every other type, including decimal, temporal, binary, large and view layouts, nested, union, map and run-end encoded types.
- Big-endian streams and metadata versions before V4 or after V5.
- Duplicate top-level field names, which cannot be represented in a row dictionary.

The reader also does not yet expose schema metadata, nullability or custom metadata. It does not provide SQL table functions, `.dbrx` import, writing, managed batch exchange, borrowed buffers or C Data and C Stream interfaces. Legacy pre-0.15 streams without continuation markers raise `FormatException`.

## Evidence

The positive and unsupported-feature fixtures in [`tests/ReactiveDB.Tests/Fixtures/ArrowIpc`](../tests/ReactiveDB.Tests/Fixtures/ArrowIpc/PROVENANCE.md) were written by the independent Apache Arrow C# implementation using [`docs/arrow-ipc/Generate.cs`](arrow-ipc/Generate.cs). `ArrowIpcTests` compares every value, null, Boolean, empty and non-ASCII string, and batch boundary in a three-batch stream. It compares the exact bits of every HALF, SINGLE and DOUBLE value in an independent floating-point stream. It also reads a one-byte-at-a-time non-seekable stream, a schema-only stream and a stream without an end marker. `ArrowIpcValidationTests` and `ArrowFlatTableTests` build malformed messages and corrupt FlatBuffers to exercise each rejection path. The packaged Native AOT smoke consumer reads a further independently generated stream, including DOUBLE negative zero and infinity and SINGLE NaN, on .NET 10 and .NET 11.
