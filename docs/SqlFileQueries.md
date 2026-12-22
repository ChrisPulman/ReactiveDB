# SQL queries over local files

`QueryFilesSqlAsync` lets a host query files beneath a granted local directory.
Set `FileTransferRoot` on a `Database` or `DatabaseFile`, then enumerate the
query result. The result is an
`IAsyncEnumerable<IReadOnlyDictionary<string, object?>>`.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var database = new Database { FileTransferRoot = args[0] };
var options = new FileQueryOptions(8 * 1024 * 1024);
await foreach (var row in database.QueryFilesSqlAsync(
    "SELECT filename, content FROM read_text('notes/**/*.txt')",
    options,
    CancellationToken.None))
{
    Console.WriteLine($"{row["filename"]}: {row["content"]}");
}
```

Run the example with a local root directory as its first command-line argument
and at least one matching text file under `notes`.

For an existing snapshot, call `snapshot.QueryFilesSqlAsync(sql, root, token)`
with the root supplied explicitly, or pass options as
`snapshot.QueryFilesSqlAsync(sql, root, options, token)`. The overloads without
options use a 16 MiB per-file limit for whole-file readers. File queries require a host-controlled,
trusted local root. Without a root the database overload rejects access with
`UnauthorizedAccessException`. Paths cannot escape the root or traverse
symbolic links. Parent traversal and remote URLs are rejected. Ordinary SQL
queries do not gain ambient file access.

## Sources and options

File sources are available in `FROM` and `JOIN`, including queries with CTEs:

| Source | Content |
| --- | --- |
| `read_csv`, `read_csv_auto` | CSV |
| `read_json`, `read_json_auto` | JSON |
| `read_ndjson`, `read_ndjson_auto` | newline-delimited JSON |
| `read_json_objects`, `read_ndjson_objects` | Complete JSON values in a single `json` column |
| `read_parquet`, `parquet_scan` | Parquet |
| `read_text`, `read_blob` | One row containing the complete file and metadata |
| `glob` | Matching file paths in the `file` column |

The first argument is a quoted path or a list of quoted paths. Patterns accept
`*`, `?` and bracket classes within path components, and `**` for recursive
directories. Matches for each input pattern are sorted ordinally. A list is
processed in its stated order, and repeated matches across its entries remain
repeated. A missing file or a pattern with no matches is an error. Discovery
has limits of 128 directory levels and 100,000 visited entries per pattern.

```sql
SELECT file FROM glob('reports/**/*.parquet');
SELECT * FROM read_csv(['daily/jan.csv', 'daily/feb.csv'], union_by_name=true);
SELECT * FROM read_csv('input/*.csv', header=true, all_varchar=true, delim=';');
SELECT json FROM read_ndjson_objects('events/*.ndjson', filename=true);
```

CSV defaults to a header and a comma delimiter. `header=false` reads rows
without a header, `all_varchar=true` retains fields as text, and `delim` (or
`sep`) chooses a single-character separator. These options apply only to CSV.
To declare names and types explicitly, use a map of quoted SQL strings:

```sql
SELECT id, name FROM read_csv('people.csv', header=true,
    columns={'id':'INTEGER', 'name':'VARCHAR'});
```

Declarations map fields by position and set their output names, even when a
header is present. The header is skipped when `header=true`. Record widths
must match the declaration, and invalid conversions fail. `columns` takes
precedence over inferred types and `all_varchar`.

`union_by_name=true` aligns columns case-insensitively across files, appending
newly encountered columns and filling missing fields with NULL. Without it,
files must have the same names in the same order. Both modes require compatible
column types. `glob` only lists file names and does not accept filename,
partition or union options.

`filename=true` adds a `filename` column. Supply a string such as
`filename='source_file'` to choose its name. Both this value and `glob`'s
`file` column use root-relative paths with `/` separators.
`hive_partitioning=true` adds string columns from `key=value` directory
components. Percent escapes in keys and values are decoded, and
`__HIVE_DEFAULT_PARTITION__` becomes SQL NULL. Empty or repeated partition
keys and metadata column names that collide with another column fail.

```sql
SELECT region, filename, amount
FROM read_parquet('sales/**/*.parquet', hive_partitioning=true, filename=true);
```

Discovery is bounded and files are reopened for streaming. CSV schema sampling
uses up to 256 rows and inferred-column JSON sampling up to 128 records. Values after the
sample must fit the inferred schema. An explicit CSV `columns` declaration
avoids type inference. File contents are not snapshot isolated: the host must
coordinate changes to files while a query is running. If the schema observed
on reopening differs from the discovered schema, the scan raises
`InvalidDataException`.
Enumeration observes cancellation and releases opened files when it finishes
or is disposed.

## Complete files and JSON values

`read_text` and `read_blob` return one row per matched file with `filename`,
`content`, `size` and `last_modified` columns. The filename is root-relative
with `/` separators, size is an `Int64` byte count, and last modification time
is a UTC `DateTimeOffset`. Binary content is an immutable `Blob`. Access its bytes through `Blob.Bytes`. Text content is
strictly decoded as UTF-8, including a byte order mark as a character. Invalid
UTF-8 raises `DecoderFallbackException`. These two readers accept paths, lists
and globs, but no named reader options.

`FileQueryOptions.MaxWholeFileBytes` limits materialized bytes per file for
these readers. The constructor accepts zero through `Array.MaxLength`. The
default is 16 MiB, and exceeding the limit raises `InvalidDataException`.
Pass a non-null options instance to the database or snapshot overload to choose
a different bound.

`read_json_objects` and `read_ndjson_objects` stream complete JSON values in
a single declared `JSON` column named `json`, retaining their raw JSON text
without schema sampling.
The latter reads newline-delimited values. Each value or line is limited to
1 MiB. These sources support the existing filename and Hive partition options.

Use a host-controlled root and parent directories. Keep the directory tree stable during queries. Path checks reject links at or below the root but cannot prevent concurrent filesystem changes between validation and opening a file. Use `all_varchar=true` to preserve CSV spellings such as leading zeros across files. JSON keys are case-insensitive and the last duplicate key in a record wins.

## Whole-file measurements

`WholeFileBenchmarks` reads a 65,536-byte ASCII file through each API with
the same SQL projection and a fresh file handle. These local BenchmarkDotNet
results used Windows x64 and .NET 10 in process with three warmups and six
measurement iterations.

| Reader | Access | Mean | Managed allocation |
| --- | --- | ---: | ---: |
| `read_blob` | Granted path | 215.6 µs | 88.73 KB |
| `read_blob` | Caller stream | 112.1 µs | 205.31 KB |
| `read_text` | Granted path | 239.8 µs | 152.98 KB |
| `read_text` | Caller stream | 150.6 µs | 333.40 KB |

Granted queries include discovery, grant validation and metadata reads.
They used less memory and took longer in this single-file workload. The
per-file byte limit bounds input size. Decoded text, query results and
intermediate rows consume additional memory.
