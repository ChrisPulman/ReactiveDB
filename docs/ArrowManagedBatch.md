# Managed Arrow batches

`ArrowIpc.ReadBatchesAsync(stream, cancellationToken)` imports validated IPC record batches into managed storage. The caller retains ownership of the stream. Each batch exposes `Length`, `ColumnCount`, `GetName(column)` and `GetValue(row, column)`.

`batch.Slice(start, length)` creates a window without copying column storage. Slices can be sliced again; row indices remain relative to the current window. Empty windows at the end are valid. Negative indices and ranges beyond the current window throw. Null validity and UTF-8/binary boundaries are preserved during decoding before windows are created. Binary values returned to callers are copied so callers cannot mutate retained storage.

## Choosing a read API

Use the batch API when a consumer can process whole columns or skip rows. Use the row API for name-keyed dictionaries. Keeping a small slice alive retains its entire decoded batch.

In a short in-process .NET 10 Windows x64 run of `ArrowBinaryBenchmarks.Read*`, counting 4,097 nullable rows with 16-byte payloads allocated 199 KiB in batches and 1,064 KiB as rows. With 1,024-byte payloads those totals rose to 5,577 KiB and 6,442 KiB. Both APIs decode the payload. This comparison excludes calls to `GetValue` that copy binary values.
