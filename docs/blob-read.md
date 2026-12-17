# Caller supplied binary input

Use stream.QueryBlobReadAsync(sql, filename, lastModified, maxBytes, cancellationToken) to select from read_blob('input') or read_text('input'). The single row exposes content, size in bytes, filename and last_modified. Binary content is a Blob; text is decoded using strict UTF8. Metadata is explicitly supplied by the caller. The stream remains open and is read from its current position. The byte limit and cancellation apply while reading. No filesystem paths are opened.
