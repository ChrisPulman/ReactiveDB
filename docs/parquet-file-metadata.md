# Parquet file metadata

Call Parquet.ReadFileMetadataAsync(stream, cancellationToken) to inspect version, row count, row group count, optional writer identification, and column count. The stream must be readable and seekable and remains open. Empty files retain their schema column count. Only the header, trailer, and compact footer are read; data pages are never decoded. Malformed markers, schemas, and inconsistent row counts throw FormatException. The current schema reader supports flat schemas.
