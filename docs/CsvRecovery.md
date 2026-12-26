# Recovering CSV rows

Reader-bound SQL can skip malformed row widths and values that cannot be converted to the declared or inferred column types. Set `ignore_errors=true` in `read_csv` or `read_csv_auto`. The default is strict. Adding a reject observer alone does not enable recovery.

```csharp
using ReactiveDB;

using var reader = new StringReader("id,name\n1,Ada\nbad,Grace\n2\n3,Lin,extra\n4,Sam\n");
var rejects = new List<CsvReject>();
const string sql = "SELECT * FROM read_csv('input', header=true, columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true, null_padding=true, rejects_limit=1)";
await foreach (var row in reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None))
{
    Console.WriteLine($"{row["id"]}: {row["name"]}");
}

foreach (var reject in rejects)
{
    Console.WriteLine($"{reject.RecordNumber}/{reject.FieldNumber}: {reject.Reason}");
}
```

The accepted IDs are 1, 2 and 4. ID 2 has a null name because `null_padding=true` fills missing trailing cells. The invalid integer and extra field are skipped. The observer receives only `3/1: Conversion` because `rejects_limit=1` caps reports, while processing continues and skips both rejected rows.

`null_padding` defaults to false. With padding disabled, a short row is a `TooFewFields` rejection. Padding does not truncate extra fields or repair conversion errors. An explicit empty field continues to follow the CSV null and empty-string rules.

`rejects_limit` is a nonnegative 64-bit integer. Its default, 0, permits unlimited reports. It limits observer notifications only. It does not limit accepted rows or stop recovery. Omit the observer with `reader.QueryCsvAutoAsync(sql, cancellationToken)` when reports are unnecessary.

Each report is `CsvReject(long RecordNumber, int FieldNumber, CsvRejectReason Reason)`. Record and field numbers are one-based. Record numbers count logical CSV records, including a header when present. Embedded line breaks inside quoted fields do not increment them. The field identifies the first missing, extra or unconvertible field. Reasons are `TooFewFields`, `TooManyFields` and `Conversion`. Reports contain only positions and reasons. The observer runs synchronously during enumeration. If it throws, enumeration stops.

These readers over `'input'` do not support `store_rejects`, because they have no database handle. File queries can store their rejects in [reject tables](SqlFileQueries.md#reject-tables) and query them with SQL.

Automatic inference uses a bounded sample of 65,536 characters. The first record sets the inferred width. With padding enabled, present cells of shorter sampled rows contribute to type inference. Once inference finishes, later conversion failures follow the same recovery rules as declared columns. Declare types explicitly when a malformed value in the sample could cause a numeric column to be inferred as text.

Recovery applies only to row width and conversion errors. Malformed quoting remains fatal, including unterminated quotes and invalid characters after a closing quote. Cancellation and other failures still propagate. Query enumeration may already have yielded valid rows before a later fatal error. The caller owns the reader and must dispose it.
