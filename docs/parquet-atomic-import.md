# Atomic Parquet imports

Use `table.InsertParquetAsync` when your projector needs the full row by stored column name. Use `table.InsertParquetByFieldIdAsync` to select a subset by [field identifier](parquet-field-identifiers.md). Both accept a readable, seekable stream. Keep it open for the duration of the call and dispose it afterwards.

## Import selected telemetry fields

This example writes a small Parquet file in memory, then imports two fields into a typed table. The aliases `id` and `reading` stay the same if the producer renames the source fields while preserving their IDs. The reader skips the diagnostic text chunk.

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ReactiveDB;

var token = CancellationToken.None;
await using var source = new MemoryStream();
ParquetField[] schema =
[
    ParquetField.Scalar("sequence", typeof(int)).WithFieldId(1),
    ParquetField.Scalar("millivolts", typeof(int)).WithFieldId(2),
    ParquetField.Scalar("diagnostic", typeof(string)).WithFieldId(3)
];
IReadOnlyDictionary<string, object?>[] rows =
[
    new Dictionary<string, object?> { ["sequence"] = 1, ["millivolts"] = 3260, ["diagnostic"] = "start" },
    new Dictionary<string, object?> { ["sequence"] = 2, ["millivolts"] = 3250, ["diagnostic"] = "sample" }
];
await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), schema, source, token);
source.Position = 0;

var table = new Table<int, (int Id, int Millivolts)>(static row => row.Id);
var fields = new Dictionary<string, int> { ["id"] = 1, ["reading"] = 2 };
var limits = new ParquetReadLimits(
    maxFileBytes: 16 * 1024 * 1024,
    maxRows: 100_000,
    maxValues: 200_000,
    maxDecodedBytes: 32 * 1024 * 1024);

var version = await table.InsertParquetByFieldIdAsync(
    source,
    fields,
    limits,
    static row => ((int)row["id"]!, (int)row["reading"]!),
    token);

Console.WriteLine($"Version {version}, rows {table.Current.Rows.Count}");
```

Use `File.OpenRead` to substitute an existing file with matching IDs and types. The example assumes both values are present. For nullable fields, decide how the projector should handle a missing reading before casting it.

## Choosing limits

Each enumeration starts with fresh counters. Limits apply cumulatively across [row groups](parquet-row-groups.md). A value equal to its limit is allowed.

| Limit | What counts |
| --- | --- |
| `MaxFileBytes` | The entire file, including the footer and unselected columns. The reader checks the length before reading the footer. |
| `MaxRows` | Rows in groups left after pruning, before individual SQL filters. |
| `MaxValues` | Physical values in selected chunks, including nulls, repeated positions and dictionary entries. |
| `MaxDecodedBytes` | Uncompressed page payloads, including level data and dictionary pages. Page headers are excluded. The reader checks the declared size before expanding a page. |

Two flat columns over 100,000 rows consume 200,000 value slots without dictionaries. A dictionary with 500 entries adds another 500 slots. Repeated fields can consume many slots per row. Allow memory for staged rows, indexes, decoder buffers and objects created by the projector in addition to the decoded byte limit.

## Publication and errors

The importer stages the projected rows and submits one insert after the reader finishes. The return value is the table version. For a durable `.dbrx` database, call the extension on the table opened inside the database write transaction. Wait for the transaction to commit before treating the import as durable.

A failed read, projection exception, duplicate key or cancellation before publication leaves no partial insert. Keep projectors free of external side effects because they can run before an error in a later group.

- Nonpositive limits throw `ArgumentOutOfRangeException`. Exceeding a limit throws `InvalidDataException`.
- Missing field IDs throw `KeyNotFoundException`. Ambiguous IDs throw `FormatException`.
- A checksum mismatch throws `FormatException` with the zero-based page number and byte offset within the chunk. Dictionary pages count toward the page number.

For inspection, pass the limits immediately before the cancellation token to `Parquet.ReadAsync`, `Parquet.ReadByFieldIdAsync` or `source.QueryParquetAsync`. These readers can yield rows before a later failure. Use the table import methods when all rows must publish together.

## Import measurements

`ParquetImportBenchmarks` compares importing full rows with selecting just the sequence and reading by field ID. Each row also contains an unused 256-character payload. Both paths use a fresh typed table and enforce reader limits. Setup verifies the committed version and every imported value.

| Rows | Full read allocation | Field ID allocation | Full read time | Field ID time |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 277.43 KiB | 74.22 KiB | 254 µs | 47 µs |
| 4,096 | 8,480.31 KiB | 1,945.43 KiB | 10.30 ms | 1.36 ms |

This short in-process BenchmarkDotNet run used Windows x64 and .NET 10, two warmups and eight measured iterations. The timings include in-memory insertion. Files with narrower unused columns will save fewer bytes. The allocation numbers measure managed allocations per operation and exclude the cost of generating the source file.
