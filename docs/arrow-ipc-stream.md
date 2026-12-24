# Arrow IPC streams and files

`ArrowIpc.ReadStreamAsync(Stream, CancellationToken)` reads rows from the [Apache Arrow IPC streaming format](https://arrow.apache.org/docs/format/Columnar.html#ipc-streaming-format). It is a bounded, pure managed reader for one subset of the format. It supports Native AOT and trimming, generates no code at runtime and has no native dependencies.

```csharp
using ReactiveDB;

await using var input = File.OpenRead("batches.arrows");
await foreach (var row in ArrowIpc.ReadStreamAsync(input, CancellationToken.None))
{
    Console.WriteLine(row["id"]);
}
```

[Temporal fields](ArrowTemporal.md) support dates, times, timestamps and durations. Binary fields use byte arrays. When a file includes an opening schema before its first block, the reader compares its fields and units with the footer before returning rows.

The stream must be readable. The reader does not need to seek. It consumes messages sequentially, changes the stream position and leaves the stream open. Argument validation happens at the call site. Reading starts during enumeration. Cancellation is checked before each message and before each row. Early disposal stops reading without closing the stream.

`ArrowIpc.ReadFileAsync(Stream, CancellationToken)` reads the [IPC file format](https://arrow.apache.org/docs/format/Columnar.html#ipc-file-format) from a readable, seekable stream. It checks the leading and trailing `ARROW1` magic and the footer length, reads the schema from the footer, then reads each record batch block in footer order using the same message validation as the stream reader. Blocks must start after the leading magic and end before the footer. The reader loads [dictionary blocks](ArrowDictionaries.md) in footer order before decoding record batches. Use `ReadFileBatchesAsync` for managed batches from a seekable file.

## Writing

`ArrowIpc.WriteStreamAsync` and `ArrowIpc.WriteFileAsync` take rows, such as query results, and an ordered dictionary mapping column names to `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `Half`, `float`, `double`, `bool`, `string` or `byte[]`. See [temporal fields](ArrowTemporal.md) and [scalar mappings](ArrowScalars.md) for the additional schema types and required decimal metadata. They return the number of rows written and leave the stream open.

The stream writer emits a V5 schema message, one record batch per 4096 rows and the end-of-stream marker. The file writer adds the leading magic, a footer with the schema and one block per record batch, the footer length and the trailing magic. Every field from a row dictionary schema is nullable. [Direct batch export](ArrowManagedBatch.md#export-a-window) preserves nullability of plain fields. Missing keys and null values clear validity bits. A column without nulls writes an empty validity buffer. Buffers are 8-byte aligned. The default writers emit plain columns and leave buffers uncompressed. [Zstandard and LZ4 frame exports](ArrowCompression.md) compress each buffer independently. Values must match the declared type exactly. Invalid arguments, schemas and values raise `ArgumentException`. Cancellation is checked before every write and every row and leaves partial output in the stream.

Use `ArrowIpc.WriteDictionaryStreamAsync` or `ArrowIpc.WriteDictionaryFileAsync` for explicit [dictionary encoding](ArrowDictionaryWriting.md). The row overloads take `(rows, schema, encoding, destination, token)`. Overloads with decimal metadata place `decimalTypes` before `encoding`. Managed batch overloads take `(batch, encoding, destination, token)`. Select columns with `ArrowDictionaryEncoding(columns, maxEntriesPerColumn, compression)`. Each selected column gets a dictionary rebuilt in first-occurrence order, with later additions emitted as deltas.

For [nested values](ArrowNested.md), `ArrowIpc.WriteNestedStreamAsync` and `WriteNestedFileAsync` accept `(rows, schema, destination, cancellationToken)`, where `schema` is an `IReadOnlyDictionary<string, ArrowNestedType>`. Overloads place `ArrowIpcCompression` before `destination`. Build descriptors with `Scalar(Type)`, `Decimal(ArrowDecimalType)`, `BinaryView()`, `Utf8View()`, `List(element)`, `LargeList(element)`, `ListView(element)`, `LargeListView(element)`, `FixedSizeList(element, size)`, `Map(key, value)`, `RunEndEncoded(value, runEndBitWidth)` and `Struct(fields)`. Lists and list views materialize as `object?[]`, structs as `Dictionary<string, object?>`, and [maps](ArrowMaps.md) as `KeyValuePair<object, object?>[]`. Map entry order and duplicate keys are preserved. Keys must be non-null and values may be null. [Run-end encoding](ArrowRuns.md) coalesces consecutive equal values, including nulls, using signed 16-, 32- or 64-bit run ends. Nested dictionary encoding is unsupported.

Tests round trip every type, extreme values, nulls, empty strings, empty results and multiple batches through both readers. The independent primitive stream is rewritten and compared value for value, and the independent `primitives.arrow` file fixture is read. Apache Arrow C# 23 also reads both formats.

## Supported subset

| Arrow element | Support |
| --- | --- |
| Framing | Encapsulated messages with the `0xFFFFFFFF` continuation marker, 8-byte padded metadata and an optional `0xFFFFFFFF 0x00000000` end-of-stream marker. A clean end at a message boundary is also accepted. |
| Metadata versions | V4 and V5. |
| Messages | One `Schema` followed by `DictionaryBatch` and `RecordBatch` messages. Empty batches are valid. |
| Fields | Top-level nullable and non-nullable fields. |
| `Int` | Signed and unsigned 8, 16, 32 and 64-bit values map to `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long` and `ulong`. |
| `FloatingPoint` | HALF, SINGLE and DOUBLE map to `System.Half`, `float` and `double`, matching Parquet FLOAT16, FLOAT and DOUBLE. Each value is read from its little-endian IEEE 754 bits, so signed zeros, subnormals, finite extremes, infinities and NaN payloads are preserved. An absent precision is the FlatBuffers default, HALF. |
| `Bool` | Bit-packed values map to `bool`. Boolean bits are independent of validity bits. |
| `Utf8` | 32-bit offsets with strict UTF-8 decoding map to `string`. |
| `Binary` | 32-bit offsets map to `byte[]`. |
| `LargeUtf8`, `LargeBinary`, `FixedSizeBinary` | Read as strings or byte arrays. Direct managed batch export preserves the physical layout. |
| `Utf8View`, `BinaryView` | [Byte views](ArrowByteViews.md) map to `string` and `byte[]`. They support nested values, dictionary values, managed batch slices and flat leased exports. |
| `Decimal`, `Interval`, `Null` | [Exact scalar mappings](ArrowScalars.md) cover all four decimal widths, three interval units and columns containing only nulls. |
| `List`, `LargeList`, `ListView`, `LargeListView`, `FixedSizeList`, `Struct`, `Map` | [Nested values](ArrowNested.md) read and write through stream and file IPC. Lists and list views map to `object?[]`; structs map to `Dictionary<string, object?>`. [Maps](ArrowMaps.md) use ordered `KeyValuePair<object, object?>[]` entries. |
| `RunEndEncoded` | [Run-end encoded values](ArrowRuns.md) use signed 16-, 32- or 64-bit run ends and coalesce consecutive equal values, including nulls. |
| Body compression | [Zstandard and LZ4 frame](ArrowCompression.md) apply per buffer. The reader detects the codec from the batch. |
| `Date`, `Time`, `Timestamp`, `Duration` | [Exact temporal conversions](ArrowTemporal.md) preserve whole days, ticks and UTC instants within the CLR range. |

Each row is a dictionary keyed by top-level field name in schema order. A null validity bit produces `null` regardless of the payload bytes. An absent field name becomes the empty string.

## Validation and limits

All metadata comes from FlatBuffers, and every offset, vtable, vector, string and inline field is checked against the metadata buffer before it is read. Message order, header types, schema endianness and field types are validated before each body allocation.

| Limit | Value |
| --- | --- |
| Metadata per message | 16 MiB, a multiple of 8 bytes |
| Body per message | 256 MiB |
| Values per dictionary, including deltas | 16,777,216 |
| Rows per record batch | 16,777,216 |
| Top-level fields | 65,536 |
| Nested schema depth | 32 |
| Schema nodes | 65,536 |

Record batches must contain one field node per field and the exact number of buffers for each field layout. Top-level node lengths must equal the batch length; nested child lengths follow their parent layouts. Null counts must be within range and must match the counted validity bitmap. A non-nullable field cannot declare nulls. Buffer offsets must be 8-byte aligned and lie within the message body. For layouts with a validity buffer, an empty bitmap requires a zero null count. A Null array has no buffers and every row must be null. A FloatingPoint type table must be present with precision HALF, SINGLE or DOUBLE. Value buffers must cover every row at the declared width. String offsets must be nonnegative, monotonic and within the value buffer. Nonzero first offsets are allowed.

List-view input ranges may overlap. The cell budget charges both physical child slots and visible slots, including repeated appearances.

Byte-view values up to 12 bytes are inline. Writers use one external payload buffer; readers accept multiple external buffers. A 256 MiB logical byte limit applies across all byte-view columns per record batch. See [Arrow byte views](ArrowByteViews.md) for the layout and validation rules.

Malformed framing, metadata and buffers raise `FormatException`, including streams that end inside a message or before the schema. Valid Arrow features outside the subset raise `NotSupportedException` with a message naming the feature.

## Explicit gaps

The following limitations apply to the IPC APIs.

- Nested dictionary encoding and unions are unsupported.
- Big-endian streams and metadata versions before V4 or after V5.
- Duplicate top-level field names, which cannot be represented in a row dictionary.

[Managed batches](ArrowManagedBatch.md) expose column names and decimal descriptors. They support slices, [leased exports](arrow-managed-export.md) and [atomic imports](arrow-atomic-import.md) into typed tables. Full schema metadata, field nullability, custom metadata and the C Data and C Stream interfaces remain unavailable. Legacy pre-0.15 streams without continuation markers raise `FormatException`.

## Evidence

The positive and unsupported-feature fixtures in [`tests/ReactiveDB.Tests/Fixtures/ArrowIpc`](../tests/ReactiveDB.Tests/Fixtures/ArrowIpc/PROVENANCE.md) were written by the independent Apache Arrow C# implementation using [`docs/arrow-ipc/Generate.cs`](arrow-ipc/Generate.cs). `ArrowIpcTests` compares every value, null, Boolean, empty and non-ASCII string, and batch boundary in a three-batch stream. It compares the exact bits of every HALF, SINGLE and DOUBLE value in an independent floating-point stream. It also reads a one-byte-at-a-time non-seekable stream, a schema-only stream and a stream without an end marker. `ArrowIpcValidationTests` and `ArrowFlatTableTests` build malformed messages and corrupt FlatBuffers to exercise each rejection path. The packaged Native AOT smoke consumer reads a further independently generated stream, including DOUBLE negative zero and infinity and SINGLE NaN, on .NET 10 and .NET 11.
