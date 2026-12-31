# SQL COPY, EXPORT DATABASE and IMPORT DATABASE

SQL file transfer is off by default. A host turns it on by naming one existing local directory:

```csharp
using ReactiveDB;

var transfer = Directory.CreateTempSubdirectory().FullName;
var database = new Database { FileTransferRoot = transfer };
_ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, label VARCHAR)", CancellationToken.None);
long written = await database.ExecuteSqlAsync("COPY items TO 'items.csv'", CancellationToken.None);
```

`DatabaseFile` has the same property. Set it to `null` to turn transfer off again. Without it, these statements raise `NotSupportedException("InterchangeUnsupported: …")`.

## Paths

- Paths are SQL string literals, resolved relative to the root; absolute local paths are allowed if they stay inside it.
- URLs, URI schemes such as `s3://` and network shares raise `NotSupportedException`. Glob characters are unsupported except for `*` and `?` in the final path component of `COPY FROM` inputs. `[` and `{` and wildcards in directory components remain unsupported.
- A path outside the root, or one that passes through a symbolic link or junction below the root, raises `UnauthorizedAccessException`.
- On Windows a path that names an alternate data stream, such as `data.csv:other`, raises `IOException`.
- The root cannot be a file-system root. Error messages do not include the path.

## COPY

```sql
COPY items TO 'items.csv';
COPY items (id, label) TO 'items.json' (FORMAT json, ARRAY true);
COPY (SELECT * FROM items WHERE id > 10) TO 'recent.parquet' (COMPRESSION zstd, OVERWRITE true);
COPY items FROM 'items.csv' (HEADER true, DELIMITER ';');
COPY items FROM ['a.csv', 'b.csv'] (HEADER true);
COPY items FROM 'sub/*.csv';
COPY items FROM ['a.csv', 'sub/part-?.csv'];
```

COPY returns the number of rows transferred. The format comes from `FORMAT csv|json|parquet` or, if absent, from the extension (`.csv`, `.json`, `.jsonl`, `.ndjson`, `.parquet`). Options are checked before any data is read or written.

Use `ExecuteReturningAsync` with `COPY items TO 'items.csv' (RETURN_FILES true)`
to obtain one row per published file. Each row contains `filename` (absolute
local path or the label `remote`) and `count` (data rows). An append reports
only the current batch. `ExecuteSqlAsync` continues to return the total count.

`COPY items FROM 'items.csv' (IGNORE_ERRORS, STORE_REJECTS, REJECTS_LIMIT 10)`
skips recoverable width and conversion failures and records up to ten rejects
in `reactivedb_rejects()`. Query `reactivedb_reject_scans()` for scan
context and counters. The same retained rows are available with masked
excerpts and physical line positions via `database.Current.GetFileDiagnostics()`.
JSON input skips conversion errors only after framing
and validating a complete value. Broken quotes, malformed JSON, decompression
failures and constraint violations still abort the atomic insertion.

When a `WriteWithRetryAsync` callback replays a `COPY FROM` after a write
conflict, the previous attempt's retained COPY rejects are removed before
the next callback starts. Rejects from other queries remain available.
An attempt that ends with an error, cancellation or an exhausted conflict
keeps its diagnostics available to the caller.

The six-argument `CsvOptions` constructor sets global forced quoting and
the line ending. `Csv.WriteAsync` accepts a stream and encoding for string
fields. `Csv.WriteValuesAsync` accepts SQL scalar rows and optional date
and timestamp layouts. Both leave the caller's stream open.

Only `COPY FROM` accepts a list of paths or leaf-name glob patterns. List entries are expanded in order, including repeated paths. Each glob matches nonrecursively, with ordinal case-sensitive matching and ordinal sorting. A glob with no matches in an existing directory raises `FileNotFoundException`. Invalid syntax raises `FormatException`. Without `FORMAT`, the first expanded path determines the format and mixed inferred formats raise `FormatException`. An explicit `FORMAT` applies to every file. `COPY TO` and database transfer paths do not accept lists or globs. [File queries](SqlFileQueries.md) support recursive globs and lists.

| Option | Applies to | Default |
| --- | --- | --- |
| `FORMAT` | all | from the extension |
| `HEADER` | CSV | `true` |
| `FORCE_QUOTE` | CSV output, all non-null fields including header | `false` |
| `NEWLINE` | CSV output, literal LF, CR or CRLF | LF |
| `DATEFORMAT`, `TIMESTAMPFORMAT` | CSV output, SQL layouts such as `%d/%m/%Y` | Canonical SQL text |
| `ENCODING` | CSV output, UTF-8 or UTF-16LE/BE (`UTF-16` selects LE) | UTF-8 without BOM |
| `RETURN_FILES` | COPY TO | `false` |
| `IGNORE_ERRORS` | CSV and JSON input | `false` |
| `STORE_REJECTS` | CSV and JSON input | Follows `IGNORE_ERRORS`. Set to false to skip without retention. |
| `REJECTS_LIMIT` | CSV and JSON input | 0, subject to session bounds |
| [`ESCAPE`](CsvEscape.md) | CSV | Same as the configured quote |
| `NULL` | CSV | Unquoted empty field |
| `DELIMITER` (`DELIM`, `SEP`), `QUOTE` | CSV | `,` and `"` |
| `ARRAY` | JSON, `TO` only | `false` (JSON Lines) |
| [`COMPRESSION`](TextCompression.md) | CSV and JSON | `auto` by suffix, or `gzip`, `zstd`, `none` |
| `MAX_DECODED_BYTES` | Compressed CSV and JSON, `FROM` only | 1 GiB per input file |
| `COMPRESSION` | Parquet, `TO` only | `uncompressed`; also `snappy`, `gzip`, `brotli`, `lz4`, `zstd` |
| `OVERWRITE` | `TO` only | `false` |
| `PARTITION_BY (column, ...)` | `TO` only | No partitioning |
| `APPEND` | `TO` only | `false` |

### Directory output

```sql
COPY items TO 'parts' (FORMAT parquet, PARTITION_BY (label));
COPY (SELECT id, label FROM items WHERE id > 100) TO 'parts'
    (FORMAT parquet, PARTITION_BY (label), APPEND);
SELECT id, label FROM read_parquet('parts/**/*.parquet', hive_partitioning=true);
```

`PARTITION_BY` or `APPEND true` makes the destination a directory, even when its name has a file extension. Extensionless directory names default to CSV. A regular file at that path always fails. Without either option, the existing single-file behavior applies.

Partition keys are distinct output column names in directory order. At least one data column must remain. COPY groups rows under the session's `buffer_max_rows` limit and writes one file per group, omitting the keys. An empty partitioned result produces an empty directory. Keys and canonical scalar values use UTF-8 percent escapes except for lowercase ASCII letters and digits. This keeps case variants distinct on case-insensitive filesystems. Empty text gives `key=`. Only the unescaped `__HIVE_DEFAULT_PARTITION__` means null. Use `hive_types` for typed values. Filesystem length limits still apply.

`APPEND` creates the directory if missing. For an existing directory it adds a uniquely named batch subdirectory in one rename. It never modifies existing files, checks their schemas or removes duplicates. Use compatible schemas and a recursive glob to read every batch. CSV and JSON files compressed with gzip or Zstandard have an additional `.gz` or `.zst` suffix.

By default an existing directory fails. **Partitioned `OVERWRITE true` replaces the entire destination directory, including previous batches.** Use a dedicated directory. Overwrite rejects links and read-only entries in the old dataset and conflicts with `APPEND true`. COPY stages the new dataset beside the destination, checks cancellation before publication and restores the old directory if the replacement rename fails. Replacement uses two renames, so concurrent readers can see a gap. File operations are outside database rollback.

### Writing

- `COPY TO` reads one consistent snapshot. Through `Database.ExecuteSqlAsync` it commits no new version.
- Single-file output is staged beside the destination and published by rename only after it is complete. An existing file fails with `IOException` unless `OVERWRITE true` is set.
- Unless a temporal layout is supplied, CSV writes each value as its `CAST(... AS VARCHAR)` text. By default, an unquoted empty field is SQL null and `""` is empty text. Use the same marker on export and import, for example `COPY items TO 'items.csv' (NULL 'NA')` and `COPY items FROM 'items.csv' (NULL 'NA')`. A quoted `"NA"` stays literal text. Markers cannot contain delimiters, quotes or line breaks.
- JSON writes booleans, strings, integers, exact decimals and finite floating-point values natively. Wide integer and decimal values retain their digits as JSON numbers. NaN, infinity, dates, timestamps, UUIDs and BLOBs are written as their `CAST(... AS VARCHAR)` text. SQL null is JSON `null`.
- Parquet keeps the declared SQL type of each column, including empty and all-null columns. BOOLEAN, 8- to 64-bit integers, REAL, DOUBLE, DECIMAL, VARCHAR, BLOB, UUID, DATE, TIME, TIMESTAMP, `TIMESTAMP_MS`, `TIMESTAMP_NS`, TIMESTAMP WITH TIME ZONE, lists, structs and maps are supported at any nesting level. `TIMESTAMP_S` is stored in milliseconds, JSON as VARCHAR and a fixed array as a list. Unpartitioned output streams when every column has a declared type.
- Parquet files must stay within the [fixed Parquet limits](parquet-reader.md#limits). `COPY TO` and `EXPORT DATABASE` [divide wide columns](parquet-write.md#page-and-group-sizes) to stay within them. A single value of about 64 MiB or more fails before the file is published, and the error names the column. Use CSV or JSON for such values.
- An expression without a declared type gets the common type of all its values, or INTEGER if it has none. This buffers the rows, subject to [`buffer_max_rows`](BufferLimits.md). Add a `CAST` to declare the type and stream unpartitioned output.
- HUGEINT, UHUGEINT, BIGNUM, INTERVAL, TIME WITH TIME ZONE, BIT, VARIANT, GEOMETRY, tuples and unions raise `NotSupportedException` before Parquet output starts. A sum declared as HUGEINT is accepted when its computed value fits a stored type. Infinite timestamps, dates outside years 1 to 9999 and the time `24:00:00` raise it while writing. An existing destination is kept in both cases.
- JSON writes lists, arrays, tuples, structs, tagged unions and maps recursively. See [nested JSON COPY](NestedJsonCopy.md) for shapes, map key restrictions and typed import. CSV does not support list, struct or map values.

### Loading

- `COPY FROM` loads an existing SQL table through the `INSERT` path, so conversions, defaults, `NOT NULL`, `CHECK`, keys, unique indexes and foreign keys apply.
- With a column list, CSV fields map to those columns in order and other columns get their defaults. Without a column list, fields map to every column in declaration order.
- CSV conversion failures identify the record and target column without printing the field value. A single input counts its header as record one.
- JSON and Parquet fields map to target columns by name. A missing field is SQL null. Nested JSON is converted according to the declared target type. For a VARCHAR target, JSON object or array text remains text.
- JSON input may be JSON Lines, concatenated objects or one array. Each record is limited to 16 MiB. `IMPORT DATABASE` accepts records of up to 1,000,000,000 bytes, so it can read every row that an export wrote.
- CSV, JSON and Parquet rows are streamed across input files without concatenating them into a list. The CSV header option applies separately to each file. When more than one file is read, CSV conversion diagnostics count data rows across all files from one, excluding headers. Width errors and the structured positions in `FileDiagnostic` count records within the current file. The insert writer buffers converted rows until all inputs succeed.
- All input files form one atomic `INSERT` statement. By default, a conversion or width error aborts the statement. With `IGNORE_ERRORS`, accepted rows still share a single insertion. Constraint failures and cancellation roll back every row in either mode, even inside a caller's transaction.

## EXPORT DATABASE and IMPORT DATABASE

```sql
EXPORT DATABASE 'backup/2026-12-19' (FORMAT parquet);
IMPORT DATABASE 'backup/2026-12-19';
```

`EXPORT DATABASE` writes into a new directory, which must not exist:

- `schema.sql`: schemas, sequences, tables (referenced tables first), unique and non-unique indexes, macros and views in dependency order, and full-text indexes.
- One data file per table, named `<table>.<format>` with the [stored word](quoted-identifiers.md) of a quoted name. A name that a file cannot have on every platform, such as `aux`, a very long quoted name, or `manifest` with JSON, becomes `table-<number>.<format>`. There is also `load.sql` with the matching `COPY` statements. When foreign keys form a cycle between tables, `load.sql` ends with the `ALTER TABLE … ADD FOREIGN KEY` statements that close it.
- `manifest.json`, written last: format marker, version, data format, schema statements, table files, the foreign keys to add after the rows, and the last value of each used sequence.

The manifest version is 1. It is 2 when the export has named types, 3 when it has schemas or quoted names, 4 when it has roles or grants, and 5 when it has macros, full-text indexes, a cycle of foreign keys, a view whose columns depend on the rows (a dynamic `PIVOT`), a `table-<number>` file, or JSON maps with composite keys. Import accepts all five. An export without such objects keeps the lower version, so older releases can read it.

The files are written to a staging directory that is renamed into place only after every file succeeds. A failure leaves nothing behind, except parent directories that had to be created. Temporary objects are not exported, and they neither hide stored objects during an export or import nor change them. A view that no longer matches its sources raises a `NotSupportedException` that names the view, and so does a manifest that would be larger than 16 MiB. Replace or drop such a view first. Host-registered typed tables cannot be exported. They raise a `NotSupportedException` that names the table. The current schema of the session does not change what is exported or where it is imported. The default format is CSV.

`IMPORT DATABASE` reads only `manifest.json`. It checks the marker, version, size (16 MiB at most), that every schema statement is a `CREATE SCHEMA`, `CREATE TYPE`, `CREATE TABLE`, `CREATE [UNIQUE] INDEX`, `CREATE VIEW` or `CREATE SEQUENCE` (in version 5 also `CREATE MACRO` or `PRAGMA create_fts_index`), that each table is listed exactly once, that its data file has the name described above and exists, and that no path passes through a link. Only then does it create the schema, load each table, add the remaining foreign keys, which checks the loaded rows, create the views whose columns depend on the rows, and restore sequence positions, all in one transaction. A malformed manifest raises `InvalidDataException`, a missing file raises `FileNotFoundException`, and an existing object raises `InvalidOperationException`. In each case the catalog is unchanged. Inside a transaction of the caller, a failed import undoes only its own changes. Versions 1 and 2 have no statements for schemas, so import creates the schemas that their table names use.

Names are written without quotes, except [names that need them](quoted-identifiers.md). COPY also accepts quoted table, column and partition names, and writes the names without encoding in CSV headers, JSON fields and Parquet columns. A `.dbrx` file remains the native database format. An export is a portable logical copy, not a replacement for it.
