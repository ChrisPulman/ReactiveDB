# Managed Arrow batches

`ArrowIpc.ReadBatchesAsync(stream, cancellationToken)` imports validated IPC record batches into managed storage. For seekable IPC files use `ArrowIpc.ReadFileBatchesAsync(stream, cancellationToken)`. Both readers resolve [dictionary indices](ArrowDictionaries.md) before returning each batch. The caller retains ownership of the stream. Each batch exposes `Length`, `ColumnCount`, `GetName(column)` and `GetValue(row, column)`.

`batch.Slice(start, length)` creates a window without copying column storage. Slices can be sliced again; row indices remain relative to the current window. Empty windows at the end are valid. Negative indices and ranges beyond the current window throw. Null validity and UTF-8/binary boundaries are preserved during decoding before windows are created. Binary values returned to callers are copied so callers cannot mutate retained storage.

IPC `LargeBinary` and `FixedSizeBinary` values are exposed as `byte[]`. `LargeUtf8` values are exposed as `string`. Null values remain null. A non-null value in a zero-width `FixedSizeBinary` field is an empty byte array. Although the large variable-width layouts use 64-bit offsets in IPC, decoded batches and values are still subject to the existing managed allocation and indexing limits.

## Choosing a read API

Use the batch API when a consumer can process whole columns or skip rows. Use the row API for name-keyed dictionaries. Keeping a small slice alive retains its entire decoded batch.

In a short in-process .NET 10 Windows x64 run of `ArrowBinaryBenchmarks.Read*`, counting 4,097 nullable rows with 16-byte payloads allocated 199 KiB in batches and 1,064 KiB as rows. With 1,024-byte payloads those totals rose to 5,577 KiB and 6,442 KiB. Both APIs decode the payload. This comparison excludes calls to `GetValue` that copy binary values.

## Export a window

Pass a managed batch or slice directly to `WriteFileAsync` or `WriteStreamAsync`. The writer uses the selected range of each column, including its validity and binary data. It writes at most 4,096 rows per record batch, waits for the destination before encoding more rows, and leaves both streams open. An empty window produces one empty record batch with its schema. Cancellation can leave partial output.

```csharp
using ReactiveDB;

var token = CancellationToken.None;
await using var input = File.OpenRead("readings.arrows");
var batch = await ArrowIpc.ReadBatchesAsync(input, token).FirstAsync(token);
var start = Math.Min(1, batch.Length);
var window = batch.Slice(start, batch.Length - start);
await using var output = File.Create("window.arrow");
long written = await ArrowIpc.WriteFileAsync(window, output, token);
Console.WriteLine(written);
```

This example skips the first row of the first batch and assumes the stream contains at least one batch. Column names, order and logical types are retained. The default writers expand dictionary indices to plain values and their output columns allow nulls because dictionary values may be null. Other columns retain schema nullability. Custom metadata and original dictionary encoding are not exported.

Use `ArrowIpc.WriteDictionaryStreamAsync(batch, encoding, destination, token)` or `ArrowIpc.WriteDictionaryFileAsync(batch, encoding, destination, token)` to rebuild dictionaries for selected columns. Configure `encoding` with `ArrowDictionaryEncoding(columns, maxEntriesPerColumn, compression)`. Values are assigned in first-occurrence order per selected column and later additions are emitted as deltas. See [dictionary writing](ArrowDictionaryWriting.md) for details.

Managed batch and slice exports retain the `LargeBinary`, `LargeUtf8` and `FixedSizeBinary` physical layouts, including the fixed byte width and zero width. Row writes using a schema of .NET `Type` values map `byte[]` to ordinary `Binary` and `string` to ordinary `Utf8`.

## Retaining an encoded batch

Use [leased IPC export](arrow-managed-export.md) to send independent streams under a byte and row limit. Each stream includes its schema. Dispose every handle, including retained copies, before awaiting the next stream. A lease remains valid after the enumerator is disposed.

## Export measurements

A short .NET 10 Windows x64 BenchmarkDotNet run compared `ArrowBinaryBenchmarks.ExportBatch` with `ExportRows`. Both wrote 4,096 prepared rows to a fresh memory stream. Every third row was null. Input preparation and decoding were outside the timed operation.

| Bytes per non-null value | Managed batch allocation | Row API allocation | Mean batch time | Mean row time |
| --- | ---: | ---: | ---: | ---: |
| 16 | 322 KiB | 653 KiB | 283 µs | 510 µs |
| 1,024 | 11,066 KiB | 14,086 KiB | 2.84 ms | 6.09 ms |

The in-process run used two warmups and eight measured iterations. The 16-byte timings varied substantially. Treat these measurements as local comparisons. The output stream still allocates its backing buffer and the encoder holds one record body at a time.
