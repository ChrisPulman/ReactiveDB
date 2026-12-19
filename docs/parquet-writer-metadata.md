# Parquet writer metadata

Pass `ParquetWriteOptions` to `Parquet.WriteAsync` or `Parquet.WriteFieldsAsync` to combine page compression, checksums, string dictionary encoding and file key/value metadata:

```csharp
using ReactiveDB;

var cancellationToken = CancellationToken.None;
await using var destination = new MemoryStream();
IReadOnlyDictionary<string, object?>[] input =
[
    new Dictionary<string, object?> { ["reading"] = 42 },
];
var rows = input.ToAsyncEnumerable();
var schema = new Dictionary<string, Type> { ["reading"] = typeof(int) };
var options = new ParquetWriteOptions
{
    Compression = ParquetCompression.Snappy,
    WritePageChecksums = true,
    DictionaryEncoding = true,
    KeyValueMetadata =
    [
        new("application", System.Text.Encoding.UTF8.GetBytes("sensor-log")),
        new("flag", null),
        new("empty", []),
    ],
};
await Parquet.WriteAsync(rows, schema, destination, options, cancellationToken);
destination.Position = 0;
var entries = await Parquet.ReadKeyValueMetadataAsync(destination, cancellationToken);
```

Metadata resides in the file footer, with entries in caller order. Duplicate and empty keys are allowed. Keys must be nonnull valid Unicode text and are encoded as UTF-8. Values are arbitrary bytes: null omits the value field; an empty array emits a present empty value. `ReadKeyValueMetadataAsync` preserves those distinctions. Each encoded key, value and the entry count is limited to 1,048,576, matching the compact reader. The reader's overall 64 MiB footer limit also applies.

Options are validated and metadata bytes copied before row enumeration and before writing output. Changes to caller metadata during enumeration do not change the footer. The metadata collection must be nonnull. An empty collection omits the optional footer field and preserves legacy output. Empty row sets can still carry metadata. The destination remains open; failures during row enumeration can leave partial output, as with the existing stream writer overloads.
