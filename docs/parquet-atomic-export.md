# Atomic Parquet export

Use Parquet.ExportAsync(rows, schema, path, cancellationToken), or rows.ExportParquetAsync(schema, path, cancellationToken). The returned count is the published row count.

Export stages a uniquely named file in the destination directory and replaces the destination only after serialization, flushing, disposal, and a final cancellation check. Enumeration and serialization failures preserve an existing destination. Only staging files created by this call are cleaned up. The directory must exist. Cancellation after publication cannot undo publication. Stream output remains available through WriteAsync, which leaves caller streams open.

The existing writer emits the trailing file metadata required by the [format specification](https://parquet.apache.org/docs/file-format/); publication waits for that complete output.
