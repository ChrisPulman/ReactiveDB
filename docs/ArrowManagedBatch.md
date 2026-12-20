# Managed Arrow batches

`ArrowIpc.ReadBatchesAsync(stream, cancellationToken)` imports validated IPC record batches into managed storage. The caller retains ownership of the stream. Each batch exposes `Length`, `ColumnCount`, `GetName(column)` and `GetValue(row, column)`.

`batch.Slice(start, length)` creates a window without copying column storage. Slices can be sliced again; row indices remain relative to the current window. Empty windows at the end are valid. Negative indices and ranges beyond the current window throw. Null validity and UTF-8/binary boundaries are preserved during decoding before windows are created. Binary values returned to callers are copied so callers cannot mutate retained storage.
