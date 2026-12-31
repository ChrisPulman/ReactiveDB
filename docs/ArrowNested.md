# Arrow IPC nested values

Use `ArrowIpc.WriteNestedStreamAsync` to write an IPC stream and `ArrowIpc.WriteNestedFileAsync` to write an IPC file. Both take an asynchronous sequence of rows, an ordered nested schema, a writable destination, and a cancellation token. The overloads that accept compression place `ArrowIpcCompression` between the schema and destination.

Reference the ReactiveDB project or package from a console application to run this complete example:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var schema = new Dictionary<string, ArrowNestedType>
{
    ["sensor"] = ArrowNestedType.Scalar(typeof(string)),
    ["samples"] = ArrowNestedType.List(ArrowNestedType.Scalar(typeof(double))),
    ["location"] = ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType>
    {
        ["building"] = ArrowNestedType.Scalar(typeof(string)),
        ["coordinates"] = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(double)), 2),
    }),
    ["adjustment"] = ArrowNestedType.Decimal(new ArrowDecimalType(8, 2)),
};

var token = CancellationToken.None;
await using var stream = new MemoryStream();
await using var file = new MemoryStream();
await ArrowIpc.WriteNestedStreamAsync(Readings(), schema, stream, token);
await ArrowIpc.WriteNestedFileAsync(Readings(), schema, ArrowIpcCompression.Lz4, file, token);

Console.WriteLine($"Stream: {stream.Length} bytes; file: {file.Length} bytes");

static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Readings()
{
    await Task.Yield();
    yield return new Dictionary<string, object?>
    {
        ["sensor"] = "boiler-1",
        ["samples"] = new object?[] { 72.5, null, 71.0 },
        ["location"] = new Dictionary<string, object?>
        {
            ["building"] = "north",
            ["coordinates"] = new object?[] { 51.5, -0.1 },
        },
        ["adjustment"] = ArrowDecimalValue.FromDecimal(0.10m),
    };
}
```

## Schema and values

Build schemas from these descriptors:

- `ArrowNestedType.Scalar(type)` describes a supported scalar CLR type.
- `ArrowNestedType.BinaryView()` describes a binary view with `byte[]` values; `ArrowNestedType.Utf8View()` describes a UTF-8 view with `string` values. See [Arrow byte views](ArrowByteViews.md).
- `ArrowNestedType.Decimal(decimalType)` supplies decimal precision, scale and width; values are `ArrowDecimalValue` instances.
- `ArrowNestedType.List(element)`, `ArrowNestedType.LargeList(element)`, `ArrowNestedType.ListView(element)` and `ArrowNestedType.LargeListView(element)` describe variable-length lists. `ArrowNestedType.FixedSizeList(element, size)` describes lists with the specified number of elements.
- `ArrowNestedType.Map(key, value)` describes an ordered sequence of key-value entries. See [Arrow maps](ArrowMaps.md).
- `ArrowNestedType.RunEndEncoded(value, runEndBitWidth)` describes [run-end encoded values](ArrowRuns.md). Run ends are signed 16-, 32- or 64-bit integers; consecutive equal values, including nulls, are coalesced into runs.
- `ArrowNestedType.Struct(fields)` describes named fields using an ordered `IReadOnlyDictionary<string, ArrowNestedType>`.
- `ArrowNestedType.SparseUnion(fields)` and `ArrowNestedType.DenseUnion(fields)` describe tagged alternatives. See [Arrow unions](ArrowUnions.md).

Represent list and list-view values with `object?[]`, struct values with `Dictionary<string, object?>`, and map values with `KeyValuePair<object, object?>[]`. Map entry order and duplicate keys are preserved. Keys must be non-null and values may be null. Nested values can contain other nested values. Scalar values must match their declared CLR type. Schema nesting is limited to 32 levels and 65,536 nodes. Nested dictionary encoding is not supported.

The caller retains ownership of the destination. Both formats also support uncompressed and compressed overloads; compression modes include `None`, `Lz4`, and `Zstandard`.

## Ownership and limits

The writer copies each row before asking for the next one, including nested arrays and binary values. A missing struct member becomes null. A null list and a present list with zero elements remain distinct. A non-null fixed-size list must have exactly the declared number of elements.

Use the managed batch stream or file writer to export a slice. The writer declares child fields nullable so a null parent can represent its hidden child slots as null. Reading a nested value with `GetValue` returns a deep copy. The leased `ExportBatchesAsync` API currently accepts flat columns only.

Set `ArrowReadLimits` when reading untrusted data. The cell budget includes every child slot, including slots hidden by a null parent. A list containing two scalar elements consumes three cells. List-view input ranges may overlap. The budget charges both physical child slots and visible slots, including repeated appearances. The reader validates list offsets and fixed-size child counts before decoding child values. A child column can contain at most 16,777,216 slots in one record batch.
