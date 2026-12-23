# CSV and JSON compression

SQL `COPY` can read and write gzip and Zstandard compressed CSV and JSON files. File transfer must be enabled by the host with `FileTransferRoot`, and the usual COPY path and format rules apply. See [SQL COPY](sql-copy.md) for setup and the other transfer options.

For CSV and JSON, `COMPRESSION` accepts `gzip`, `zstd` or `zstandard`, `none` or `uncompressed`, and `auto`. The default is `auto`. Auto selects gzip for a `.gz` suffix and Zstandard for `.zst` or `.zstd`, ignoring case. A path without one of those suffixes is uncompressed. The compression suffix is removed when inferring the underlying format, so `items.csv.gz` is CSV and `items.json.zst` is JSON.

An explicit codec takes precedence over the suffix. For example, `COMPRESSION gzip` writes gzip even to a name ending in `.zst`, while `COMPRESSION none` treats a `.gz` file as uncompressed. Use a matching codec when reading it back. For a list or glob of input files, auto chooses compression separately for each resolved file, allowing differently compressed files of the same format in one import.

```sql
COPY items TO 'items.csv.gz' (COMPRESSION gzip);
COPY items FROM 'items.csv.gz' (COMPRESSION auto, MAX_DECODED_BYTES 10485760);

COPY items TO 'items.json.zstd' (FORMAT json, ARRAY true, COMPRESSION zstandard);
COPY items FROM ['first.json.gz', 'second.json.zst'] (FORMAT json, COMPRESSION auto);

-- An explicit codec overrides the file name.
COPY items TO 'items.csv.zst' (FORMAT csv, COMPRESSION gzip);
COPY items FROM 'items.csv.zst' (FORMAT csv, COMPRESSION gzip);
```

For compressed CSV and JSON `COPY FROM`, `MAX_DECODED_BYTES` is a positive integer limit on decoded bytes for each input file. Its default is 1 GiB (1,073,741,824 bytes). It is an input option and does not set an output size limit. A multi-file import applies the limit separately to each compressed file. The limit bounds decoded input, including decoder read-ahead, rather than the memory used by materialized rows or SQL operators. A decoding failure or exceeded limit fails the import, with no rows inserted by that COPY statement.

These text compression choices are distinct from Parquet's internal page compression. `MAX_DECODED_BYTES` and text input compression options do not apply to Parquet input.

The Zstandard reader caps its history window at 64 MiB. The writer enables
frame checksums. Concatenated gzip members and Zstandard frames form a single
decoded stream, so they may split a record or even a UTF-8 character. A full
read checks the end of the stream. Consumers that stop early cannot validate
unread data.

## Rooted file queries

Use the same suffixes and codec names in CSV and JSON table functions. Set
`compression` to override suffix detection and `max_decoded_bytes` to bound
each compressed input. Schema discovery and execution reopen the source and
apply the limit independently. The compressed CSV reader uses the discovered
types during replay, including when `sample_size=-1` scans the whole input.

```sql
SELECT * FROM read_csv('items.csv.gz', compression='gzip', sample_size=-1);
SELECT * FROM read_json_auto('events.json.zst', max_decoded_bytes=10485760);
```

## Compressed streams

The caller-owned stream query APIs also support `QueryCompression.Zstandard`, alongside their existing gzip, Brotli and zlib choices. Select the codec explicitly and supply a positive `int` decoded-byte limit. The decoder is disposed after enumeration and leaves the caller's stream open, including on early disposal or failure. The limit includes decoder read-ahead and does not bound query or result memory.

```csharp
using System;
using System.IO;
using System.Threading;
using ReactiveDB;

await using var input = File.OpenRead("items.csv.zst");
await foreach (var row in input.QueryCsvAutoAsync(
    QueryCompression.Zstandard,
    10 * 1024 * 1024,
    "SELECT * FROM read_csv_auto('input')",
    CancellationToken.None))
{
    Console.WriteLine(row["id"]);
}
```

`QueryJsonAutoAsync` has a corresponding compressed-stream overload with schema sample and per-object byte limits in addition to `maxDecodedBytes`. These stream APIs read from the supplied stream and do not infer compression from a file name.
