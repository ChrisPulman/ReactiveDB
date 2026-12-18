# Portable API smoke checks

The installed `samples/Smoke` executable materializes public API results for:

- Positional SQL inserts and named SQL query bindings, preserving Unicode and apostrophes.
- Atomic `ExecuteBatchAsync` schema creation and insertion with the affected row count.
- `DatabaseBackup.WriteToStreamAsync`, integrity verification and a reopened standalone backup, preserving SQL nulls and Unicode.
- Parquet string dictionary output with page checksums, footer metadata and a complete read of repeated Unicode and null values.

All files live in the sample temporary directory and are removed afterward. A mismatched result returns exit code 1, matching the existing smoke convention. The helper uses SQL tables and explicit column types without reflection serialization or external dependencies.

Run with `dotnet run --project samples/Smoke -c Release -f net10.0` and repeat with `net11.0`. The same checks run when the sample is published with Native AOT.

Dictionary encoding follows the [Parquet encoding specification](https://parquet.apache.org/docs/file-format/data-pages/encodings/), which stores distinct values in a dictionary page and indices in data pages. Repeated strings ensure the opted-in dictionary path is exercised.
