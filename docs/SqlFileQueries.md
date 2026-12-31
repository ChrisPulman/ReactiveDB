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
queries do not gain ambient file access. See [SQL integration](SqlIntegration.md)
for explicitly registered managed file readers and HTTP sources.

## Sources and options

File sources are available in `FROM` and `JOIN`, including queries with CTEs:

| Source | Content |
| --- | --- |
| `read_csv`, `read_csv_auto` | CSV |
| `read_json`, `read_json_auto` | JSON |
| `read_ndjson`, `read_ndjson_auto` | newline-delimited JSON |
| `read_json_objects`, `read_ndjson_objects` | Complete JSON values in a single `json` column |
| `read_parquet`, `parquet_scan` | Parquet |
| `parquet_file_metadata`, `parquet_metadata`, `parquet_schema`, `parquet_kv_metadata` | [Parquet metadata](#parquet-metadata) without reading data |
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
without a header, `all_varchar=true` retains fields as text, and `delim`, `sep`
or `delimiter` chooses a single-character separator. `quote` selects a
single-character quote. [`escape`](CsvEscape.md) defaults to the quote. Set it
to a distinct character to prefix embedded quotes and escapes in quoted fields.
The `nullstr` option selects the null marker. A quoted marker
remains text unless `allow_quoted_nulls=true`. `skip` skips that many logical records before the header, once
per file, including records containing quoted newlines. These options apply
only to CSV.
To declare names and types explicitly, use a map of quoted SQL strings:

```sql
SELECT id, name FROM read_csv('people.csv', header=true,
    columns={'id':'INTEGER', 'name':'VARCHAR'});
```

Declarations map fields by position and set their output names, even when a
header is present. The header is skipped when `header=true`. By default, record
widths must match the declaration and invalid conversions fail. `columns` takes
precedence over inferred types and `all_varchar`.

CSV `sample_size` defaults to 256 accepted data records per file. A positive
integer chooses a bounded sample, while `-1` discovers the full file
incrementally without retaining all sampled rows. An explicit `columns` map
avoids type inference. `null_padding=true` fills missing trailing fields with
SQL NULL. With `ignore_errors=true`, records with width or conversion errors
are skipped. Invalid headers and malformed quoting remain fatal.

Full sampling reads every record during discovery. Execution checks the
schema again and rewinds the granted file to stream data. Inferred columns
with `ignore_errors=true` also use a second pass at execution to avoid
buffering an unbounded number of invalid rows. Declaring columns avoids
sampling. The sample count limits records, not bytes in one field.

In a Windows x64 .NET 10 in-process BenchmarkDotNet run, `FileDialectBenchmarks`
counted and summed 8,192 telemetry records per query. After six warmups and
ten measurement iterations, the default sample averaged 4.78 ms and allocated
1.57 MB per query. Explicit columns averaged 5.07 ms and 1.53 MB. Full sampling
averaged 12.27 ms and 4.17 MB. Allocations include parsing across passes and
do not measure peak retained memory.

### CSV columns, comments and date formats

These options are off unless a query names them. Names match without regard to
case.

| Option | Value | Effect |
| --- | --- | --- |
| `types` | Map, such as `{'zip':'VARCHAR'}` | Declares the type of the named columns. The other columns are inferred, or text with `all_varchar=true`. |
| `names` | List, such as `['id','name']` | Sets the output names in order. The list must have one name for each column. |
| `force_not_null` | List of names | An unquoted null marker in these columns is text. An empty field becomes empty text, and `NA` stays `NA` with `nullstr='NA'`. A field that `null_padding` adds stays null. |
| `comment` | One character | Starts a comment outside quoted fields, up to the end of the line. |
| `dateformat` | Layout, such as `'%d/%m/%Y'` | Reads `DATE` columns. |
| `timestampformat` | Layout, such as `'%d/%m/%Y %H:%M'` | Reads timestamp columns. |
| `auto_detect` | `true` or `false` | Detects the delimiter, quote, escape and header that the query does not name. The default is `false`. |

```sql
SELECT * FROM read_csv('orders.csv', comment='#', dateformat='%d/%m/%Y',
    types={'zip':'VARCHAR'}, force_not_null=['note']);
SELECT * FROM read_csv('export/*.csv', auto_detect=true);
```

An unknown name, a repeated name, or a name list with a different number of
columns raises `FormatException`. With `union_by_name=true`, a name in `types`
or `force_not_null` must exist in at least one file. `columns` already declares
every name and type, so it cannot be combined with `names` or `types`.

`names` does not change the header setting. The first record is still skipped as
a header by default. Set `header=false` for a file without a header.

The options apply in this order: comments, `skip`, header, `null_padding`, null
rules and types. A line with only a comment, also after spaces, is not a record.
`skip` and reject record numbers do not count it. For a comment after data, the
text before the comment character is kept, including spaces. The comment
character cannot be the delimiter, quote or escape, or occur in the null marker.
Quote a value that contains it.

Date layouts use the fields of [`strptime`](ParseDates.md). A column is inferred
as `DATE` when every sampled value matches `dateformat`, and as a timestamp when
every sampled value matches `timestampformat`. The layouts have priority over
other types, so `dateformat='%Y%m%d'` reads `20260203` as a date. A timestamp
layout with a zone field gives `TIMESTAMPTZ`, and one with `%n` gives
`TIMESTAMP_NS`. `timestampformat` replaces the default ISO timestamp layouts.
The layouts also apply to `DATE` and timestamp columns in `types` and `columns`.

### Dialect detection

With `auto_detect=true`, detection reads the first 65,536 characters of each
file. It tries the delimiters `,`, `;`, tab and `|`, the quotes `"` and `'`, and
a doubled quote or `\` as the escape. Each file has its own result. An option in
the query is always used as given and limits what is tried.

A candidate must read the sample without a quoting error. The best candidate has
the most records with the expected number of columns, then the most quoted
fields, then the most columns. The first candidate in the order above wins a
tie. A candidate with several columns needs more than half of the records to
agree.

The first record is a header when it equals the names in `columns` or `names`,
or when a column has text above values of another type. If all columns are text,
the first record is data and the names are `column0`, `column1` and so on. Set
`header=true` if such a file has a header. Files with decimal commas and no
header can be ambiguous, so set `delim` for them.

If the sample has no complete record, the query fails and asks for the dialect.
If no candidate can read the sample, the default dialect is used and reports the
position of the error. SQL text readers over `'input'` and `COPY` do not have
these options.

Use `FileQueryOptions.CsvRejected` to observe skipped records.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

await CsvRejectExample.ReadAsync(args[0], CancellationToken.None);

internal static class CsvRejectExample
{
    public static async Task ReadAsync(string root, CancellationToken token)
    {
        var database = new Database { FileTransferRoot = root };
        var options = new FileQueryOptions(16 * 1024 * 1024)
        {
            CsvRejected = static (path, reject) =>
                Console.WriteLine($"{path}: record {reject.RecordNumber}, field {reject.FieldNumber}, {reject.Reason}")
        };
        const string sql = "SELECT * FROM read_csv('data/*.csv', header=true, "
            + "columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true, rejects_limit=10)";
        await foreach (var row in database.QueryFilesSqlAsync(sql, options, token))
        {
            Console.WriteLine(row["id"]);
        }
    }
}
```

The callback receives a root-relative path and a `CsvReject`. Record numbers
are one-based logical records within each file, including skipped records and
the header. Field numbers are one-based. Reports are emitted during execution,
not schema discovery. `rejects_limit` caps reports per file, with zero meaning
unlimited. Reaching the cap does not stop recovery.

### Reject tables

Add `store_rejects=true` to `read_csv` or `read_csv_auto` to query skipped
records with SQL. It requires `ignore_errors=true`. The callback still works and
receives the same records.

```sql
-- Run with QueryFilesSqlAsync.
SELECT * FROM read_csv('import/*.csv', ignore_errors=true, store_rejects=true);

-- Run with QuerySql or ExecuteSqlAsync on the same handle.
SELECT file, record_number, column_name, error_code FROM reactivedb_rejects();
SELECT file, rejected_records, stored_rejects FROM reactivedb_reject_scans();
RESET REJECTS;
```

`reactivedb_rejects()` returns one row for each stored record, in the order in
which the records were skipped.

| Column | Content |
| --- | --- |
| `query_id` | Number of the file query in this session. Each enumeration is a new query. |
| `scan_id` | Number of the pass over one file. |
| `file` | Path relative to the root. |
| `record_number`, `field_number` | One-based position, as in the callback. |
| `column_name`, `column_type` | Column at that position. NULL for a record with too many fields. |
| `error_code` | `CSV_CONVERSION`, `CSV_TOO_FEW_FIELDS` or `CSV_TOO_MANY_FIELDS`. |
| `error_type` | Name of the `CsvRejectReason`. |

`reactivedb_reject_scans()` returns one row for each pass over a file that has
stored rejects, in the order of `scan_id`. It has `query_id`, `scan_id` and
`file`, the settings that were used after detection (`delimiter`, `quote`,
`escape`, `comment`, `null_string`, `header`, `skip`), the lists `column_names`
and `column_types`, and two counts. `rejected_records` counts every skipped
record of the pass. `stored_rejects` counts those that are still in
`reactivedb_rejects()`. Values of the input are never stored.

The tables belong to the session of the `Database` or `DatabaseFile` handle.
Snapshots of the handle share them, and other handles do not see them. They are
not written to the database file. A rollback keeps them. `RESET REJECTS` clears
them immediately, also inside a transaction, and the numbering continues.

A record is stored when it is skipped, so a query that is cancelled, fails or
stops early keeps the rejects up to that point. A query reads the tables as they
were when it was bound. Schema discovery stores nothing.

| Limit | Effect |
| --- | --- |
| `rejects_limit` | Stops storing and reporting for one file. Zero means no limit for each file. |
| 10,000 rejects in a session | The oldest rejects are removed first. |
| 2,097,152 characters of file names, null markers, column names and types | The oldest rejects are removed until the new description fits. The rejects of a file whose description alone exceeds the limit are not stored. |

No limit stops recovery. When `stored_rejects` is less than `rejected_records`,
some rejects were not kept. Cancellation, malformed quoting, invalid headers and
damaged compression always end the query and are not rejects.

`union_by_name=true` aligns columns case-insensitively across files, appending
newly encountered columns and filling missing fields with NULL. Without it,
files must have the same names in the same order. Both modes require compatible
column types. `glob` only lists file names and does not accept filename,
partition or union options.

`filename=true` adds a `filename` column. Supply a string such as
`filename='source_file'` to choose its name. Both this value and `glob`'s
`file` column use root-relative paths with `/` separators.
`hive_partitioning=true` adds string columns from `key=value` directory
components. The reader decodes percent escapes in keys and values.
Only the raw `__HIVE_DEFAULT_PARTITION__` becomes SQL NULL. A percent-encoded
spelling of that marker remains text, as in [partitioned COPY](sql-copy.md#directory-output). Empty or repeated partition
keys and metadata column names that collide with another column fail.

```sql
SELECT region, filename, amount
FROM read_parquet('sales/**/*.parquet', hive_partitioning=true, filename=true);
```

Partition columns are text unless you declare a type. Use `hive_types` to
declare one for each partition that needs it. It requires
`hive_partitioning=true`. An unknown partition name or a value that does not
match its type raises `FormatException` before any file is opened.

```sql
SELECT region, amount
FROM read_parquet(
    'sales/**/*.parquet',
    hive_partitioning=true,
    hive_types={'year':'INTEGER','day':'DATE'})
WHERE year = 2026 AND amount > 100;
```

## Partition skipping

CSV and JSON sources can also skip files using the exposed filename, including
an alias such as `filename='origin'`. The same rules apply to the built-in
`filename` of `read_text` and `read_blob`. Paths use root-relative spelling
and forward slashes. A filter such as `WHERE origin='log/b.csv'` can be
combined with Hive predicates.

A file is not opened when its partition values prove that no row can pass the
`WHERE` clause. In the example above, a file below `year=2025` stays closed.
This applies to all table readers and needs no option.

The proof uses the comparison rules of the query, with `AND`, `OR`, `NOT` and
nulls. These conditions can decide a file when they only read partition columns
and constants: comparisons, `IN`, `BETWEEN`, `IS NULL`, `IS DISTINCT FROM`,
`LIKE`, `ILIKE`, `GLOB`, arithmetic and `CAST` to a scalar type. All other
conditions, such as function calls, subqueries and `CASE`, count
as unknown. A file with an unknown result is always read.

| Statement | Files are skipped |
| --- | --- |
| One source | Yes, for qualified and unqualified partition names. |
| Inner or cross join | Yes, for partition names qualified with the alias of the file source. |
| `LEFT`, `SEMI` or `ANTI` join | Yes, when the file source is the first source. The name must be qualified. |
| `RIGHT`, `FULL`, `NATURAL`, `ASOF` or `POSITIONAL` join | No |
| Set operation, sample, pivot, or a file source inside a subquery or common table expression | No |

A partition that some input paths do not have never skips a file, because the
other files can store a column with that name.

### How skipped schemas are checked

- The path of every file is checked. Invalid partition names, values that do
  not match `hive_types`, and partition names that differ between files fail,
  even for a skipped file.
- Without `union_by_name`, the stored columns of a skipped file are not
  checked, because the file is not opened. It is treated as if it has the
  columns of the first file that is read. A different column list, an
  incompatible type or damaged content is reported only by a query that reads
  the file. Column types are combined from the files that are read, so a wider
  type in a skipped file does not change the result type.
- With `union_by_name=true`, the result columns depend on every file. Each
  skipped file is opened once to read its columns, but its rows are not read.
- When every file is skipped, the first file is opened to supply the columns of
  the empty result.

Rejected-record callbacks and row errors of a skipped file are not raised, and a
random function in the `WHERE` clause runs for fewer rows.

Discovery is bounded and files are reopened for streaming. Inferred-column JSON
sampling uses up to 128 records. Set `sample_size` for another number of
records, or to `-1` for the whole file when a field can first appear in a late
record. The sampled records are not retained, but the file is read twice.
Values after a bounded sample must fit the inferred schema, unless CSV recovery
skips an invalid record.

```sql
SELECT id, city
FROM read_ndjson_auto('events.jsonl', sample_size=-1);
```

File contents are not snapshot isolated: the host must coordinate changes to
files while a query is running. If the schema observed
on reopening differs from the discovered schema, the scan raises
`InvalidDataException`.
Enumeration observes cancellation and releases opened files when it finishes
or is disposed.

## Parquet row-group pruning

Local `read_parquet` and `parquet_scan` queries can skip row groups using footer statistics and, for supported integer equality predicates, Bloom filters. The eligible shape is a simple `SELECT` from one file source with an optional source alias, `WHERE` predicate and supported `ORDER BY`. Paths, lists and globs can resolve to multiple files. The same conservative signed flat `INT32` and `INT64` predicate rules used by [stream Parquet pruning](ParquetPruning.md) apply. For example, a compatible `id = 42` predicate can use statistics and a Bloom filter when available.

Pruning is enabled by default. Set `FileQueryOptions.ParquetScan` to a `ParquetScanOptions` to change it or observe decisions. `EnableBloomFilterPruning = false` keeps statistics pruning but disables Bloom probes. `EnableRowGroupPruning = false` disables both. `RowGroupVisited` receives the zero-based row-group index and whether it was skipped. The index restarts for each file. The callback applies to the data scan, not schema discovery, and does not include a file path.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var root = Directory.GetCurrentDirectory();
var database = new Database { FileTransferRoot = root };
var options = new FileQueryOptions(16 * 1024 * 1024)
{
    ParquetScan = new ParquetScanOptions
    {
        RowGroupVisited = static (index, skipped) =>
            Console.WriteLine($"Row group {index}, skipped {skipped}")
    }
};
const string sql = "SELECT id FROM read_parquet('sales/*.parquet') AS p WHERE id = 42 ORDER BY id";
await foreach (var row in database.QueryFilesSqlAsync(sql, options, CancellationToken.None))
{
    Console.WriteLine(row["id"]);
}
```

The example assumes the files contain a compatible physical signed integer `id` column. The full SQL predicate still runs on rows from retained groups. Missing, unusable or inconclusive optional metadata retains the affected group unless another safe condition excludes it. Bloom filters may produce false positives, so a retained group does not imply a match.

Pruning is conservative. Complex query shapes retain all row groups, and unsupported predicates do not supply a pruning proof. If the physical column names, order or types differ across files, pruning is disabled for the scan to avoid changing union or conversion semantics. Matching physical schemas may still use pruning when filename or Hive partition columns are requested. Partition columns skip complete files as described in [partition skipping](#partition-skipping), and only physical data-column predicates select row groups. File discovery, root restrictions and the lack of snapshot isolation described above still apply.

## Parquet limits

`read_parquet` rejects files outside the [fixed Parquet limits](parquet-reader.md#limits), for example a page of more than 64 MiB
or a row group of more than 16,777,216 rows. `FileQueryOptions.MaxWholeFileBytes` does not apply to Parquet files.

## Parquet metadata

Four functions describe Parquet files from their footers. Data pages are never
decoded, so the functions also work when the pages of a file are damaged.

| Function | One row for each | Columns after `file_name` |
| --- | --- | --- |
| `parquet_file_metadata` | File | `created_by`, `num_rows`, `num_row_groups`, `format_version`, `num_columns` |
| `parquet_metadata` | Column chunk | `row_group_id`, `path_in_schema`, `column_id`, `encodings`, statistics, `compression`, `num_values`, `data_page_offset`, `dictionary_page_offset`, `total_compressed_size`, `total_uncompressed_size` |
| `parquet_schema` | Schema node, including the root | `name`, `type`, `type_length`, `repetition_type`, `num_children`, `converted_type`, `scale`, `precision`, `field_id`, `logical_type`, `sql_type`, `column_id`, `field_path` |
| `parquet_kv_metadata` | Key-value entry | `key`, `value`, `ordinal` |

```sql
SELECT file_name, num_rows FROM parquet_file_metadata('sales/**/*.parquet');
SELECT name, sql_type FROM parquet_schema('sales/2026.parquet');
SELECT * FROM parquet_kv_metadata('sales/2026.parquet') ORDER BY ordinal;
```

The functions accept a path, a list or a pattern under the same root rules as
the readers, but no named options. Rows follow the order of the files and, in
each file, the order of the footer. `file_name` is relative to the root.

The column types are fixed:

- Counts, sizes, positions and codec identifiers are `BIGINT`.
- `stats_min`, `stats_max`, `stats_min_value` and `stats_max_value` are
  `VARCHAR`, because each column of a file can have another type. Cast them to
  compare numbers, for example `CAST(stats_max_value AS BIGINT)`. Binary bounds
  are escaped. The matching `_raw` columns hold the stored bytes as `BLOB`.
- `key` and `value` are `BLOB`. Repeated keys are kept, and `ordinal` is the
  position of an entry in the footer, starting at zero.
- `field_path` is `VARCHAR[]` without the root.

A statistic that the file does not store is NULL. A bound that cannot be decoded
is NULL as text, but its bytes are still available. An invalid footer raises
`FormatException`, and an encrypted file raises `NotSupportedException`.

The same functions over a caller-owned stream, such as
`parquet_metadata('input')`, are described in
[Query Parquet metadata](parquet-metadata-query.md). There, bounds keep their CLR
type, and `SELECT *` leaves out `ordinal`.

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
The latter reads newline-delimited values. The default limit per value or line is
1 MiB. Use `maximum_object_size` to set the byte limit. These sources support the existing filename and Hive partition options.

Use a host-controlled root and parent directories. Keep the directory tree stable during queries. Path checks reject links at or below the root but cannot prevent concurrent filesystem changes between validation and opening a file. Use `all_varchar=true` to preserve CSV spellings such as leading zeros across files. JSON keys are case-insensitive and the last duplicate key in a record wins.

## Text discovery and limits

`await stream.SniffCsvAsync("'data.csv', header=true", token)` samples a
caller-owned UTF-8 stream from its current position. The stream stays open
and advances. The result includes delimiter, quote, escape, header, ordered
columns and a `ReaderInvocation` suitable for a subsequent rooted query.
Empty input with no declared columns yields an empty schema. Detection uses
the same tie order as the rooted CSV reader.

`auto_type_candidates=['BIGINT','DATE']` restricts CSV inference. Selection
order is BOOLEAN, BIGINT, DOUBLE, DATE, TIME, TIMESTAMP and VARCHAR, regardless
of list order. VARCHAR remains the fallback for unmatched or all-null values.
Use explicit decimal declarations for exact fractional values.

`FileQueryOptions.MaxRecordCharacters` counts decoded UTF-16 units in each
CSV record including syntax and the first terminator character.
`MaxBufferedCharacters` limits decoded CSV field text or JSON source text
in the replay sample per reader. Both accept zero. These limits exclude
collection overhead, fixed parser buffers and the separately bounded dialect
sample. They default to the maximum values of int and long respectively.

CSV has no default column-count limit. A separator-only record can therefore
allocate field arrays, generated names and inference state while contributing
zero field-text payload. The whole-file byte limit applies to `read_text` and
`read_blob`. Set `MaxRecordCharacters` to a host-selected bound when accepting
untrusted CSV. The parser checks that bound before retaining each next
character, including a delimiter. An optional column-count or decoded-memory
budget covering collection and schema overhead would provide a more direct
bound for very wide input and is recommended as future work.

JSON readers accept `maximum_depth` from 1 to 256 (default 64) during parsing,
sampling and raw validation, and `maximum_object_size` in UTF-8 bytes per
value (default 1 MiB). For object-valued columns, `map_inference_threshold`
selects MAP(VARCHAR, JSON) above the specified distinct field count.
`-1` disables this criterion. A `field_appearance_threshold` from 0 to 1
selects a map when average field presence across sampled objects falls below
that fraction. Both criteria are disabled by default. Child values stay JSON.

For a reported input error, inspect `exception.Data[nameof(FileDiagnostic)]`.
The diagnostic gives a stable code, portable file identity, logical record,
field or JSON path and available line and byte positions. Its excerpt is always
`[redacted]`. `FileQueryOptions.Rejected` receives the same shape for skipped
CSV rows within the reporting limit. Existing CSV callbacks remain available.
Use `database.Current.GetFileDiagnostics()` to read the session's retained
CSV and COPY rejects in the same order as `reactivedb_rejects()`. The SQL
tables retain the schema and dialect context separately. An insertion
constraint failure has code `COPY_CONSTRAINT`. A check performed after the
cursor closes has no current record, so the file and location are empty,
the record number is zero and the physical line is null.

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
