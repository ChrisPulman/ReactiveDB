# Parquet row-group pruning

Stream-bound Parquet queries can skip a row group when usable footer statistics
or a supported Bloom filter rule out a match. The full SQL predicate still
filters every row decoded from retained groups. A Bloom filter can establish
absence, while a positive probe means only that a value may be present.

## Write optional Bloom filters

Writing filters is opt-in. `ParquetWriteOptions.BloomFilterBytes` defaults to
zero, which writes no Bloom filters. A positive value must be a multiple of 32
and no greater than 134,217,728 bytes per column chunk.

```csharp
using ReactiveDB;

IReadOnlyDictionary<string, object?>[] rows =
[
    new Dictionary<string, object?> { ["x"] = 7 },
    new Dictionary<string, object?> { ["x"] = 42 }
];
await using var destination = File.Create("readings.parquet");
await Parquet.WriteAsync(
    rows.ToAsyncEnumerable(),
    new Dictionary<string, Type> { ["x"] = typeof(int) },
    destination,
    new ParquetWriteOptions { RowGroupSize = 4096, BloomFilterBytes = 1024 },
    CancellationToken.None);
```

The writer adds a filter to every non-BOOLEAN physical leaf, including nested
fields. Nulls do not enter the filter. An all-null chunk can therefore have an
empty filter. The configured size applies separately to each eligible column
chunk in every row group, so total filter storage grows with both counts.
Writing filters for a type does not imply that SQL pruning supports that type.

## Configure a stream scan

```csharp
using ReactiveDB;

await using var stream = File.OpenRead("readings.parquet");
await foreach (var row in stream.QueryParquetAsync(
    "SELECT x FROM read_parquet('input') WHERE x IN (7, 42)",
    null,
    new ParquetScanOptions
    {
        EnableRowGroupPruning = true,
        EnableBloomFilterPruning = true,
        RowGroupVisited = (index, skipped) => Console.WriteLine($"{index}: {skipped}")
    },
    CancellationToken.None))
{
    Console.WriteLine(row["x"]);
}
```

The second argument supplies optional read limits. Both pruning options default
to true. Set `EnableBloomFilterPruning = false` to use statistics without Bloom
probes. Set `EnableRowGroupPruning = false` to disable both forms of pruning and
compare against a full scan. The input stream must support reading and seeking.
`RowGroupVisited` reports the zero-based row-group index and whether it was
skipped. A retained group may still produce no result rows.

Supported predicates combine signed-integer comparisons (`=`, `!=`, `<>`, `<`,
`<=`, `>`, `>=`) with `AND`, `OR`, `NOT`, parentheses, `BETWEEN` and `IN`.
Comparisons may place the integer literal before the column, such as `10 < x`.
An OR keeps a group if either branch could match. Negation applies to each
comparison before exclusion, so a mixed group can satisfy both a comparison
and its opposite on different rows.

Statistics are checked first. For groups still capable of matching, Bloom
pruning supports equality on flat signed INT32 and INT64 columns, reversed
equality, `IN` and negated inequality, combined with `AND` and `OR`. Examples
include `x = 42`, `42 = x`, `x IN (7, 42)` and `NOT (x <> 42)`. Range predicates
continue to rely on statistics. SQL Bloom pruning does not cover strings,
nested fields or other physical types.

The reader fetches a bounded Bloom header and only the required 32-byte blocks.
Each required block is read once per column chunk. `ReadBloomFiltersAsync` and
`ProbeBloomFiltersAsync` remain available for explicit inspection and probing.

The writer records exact minimum and maximum values for flat signed INT32
and INT64 columns. It omits bounds for all-null groups. The reader checks
column ordering, physical type, path, encoded width and bounds before use.

Missing or unusable bounds cannot prove exclusion. A validated Bloom filter
can still rule out an equality match, including for a chunk containing only
nulls. Likewise, a missing or unsupported filter leaves the statistics proof
intact. Malformed or truncated optional filter data discards tentative absence
findings for that column. A group is read whenever the combined evidence
cannot rule it out. Cancellation and other I/O errors propagate to the caller.
Unsupported query forms fall back to reading data and evaluating SQL.

Flat signed integer predicates can also use a validated pair of column and offset
indexes. Eligible scans skip proven-disjoint page payloads in indexed filter
columns and evaluate the SQL predicate on retained rows. Projected columns
without a usable page selection still read their full chunks. Missing or
structurally invalid indexes leave the affected column on the full-read path.
Set `EnablePageIndexPruning` to `false` to disable this step independently.
`PagesSkipped` reports the zero-based row group and the number of data pages
excluded by indexes. Index reads are capped at 4 MiB per index. A page header
that cannot be validated from a 256-byte prefix leaves its chunk on the
full-read path. The decoder can skip payload reads while keeping the original
chunk buffer size.

Set `ParquetScanOptions.FileRowNumber` to the name of a virtual `BIGINT` column.
Its values are zero-based offsets in the physical file and restart at zero for
each file, including repeated paths. Skipped groups, skipped pages, and SQL
filters leave gaps. The name must be distinct from physical and other virtual
columns, ignoring case. The option applies to stream and host-granted file queries.

Set `ReadUnknownLogicalTypesAsPhysical` to `false` to reject a future logical
annotation at schema binding, with the field path in the error. Set it to `true`
to use physical values, including binary storage as bytes even if legacy
metadata describes it as text. Leave it unset for compatibility with existing
readers. The option is available on `ParquetReadLimits` for managed reads and
on `ParquetScanOptions` for SQL. A stream SQL scan option takes precedence
when both options specify a policy.

Stream SQL queries can project flat columns and nested leaves used in supported
select expressions, predicates, and ordering. Host-granted file queries can project
columns in the supported single-source pruning query forms. Collection transforms of the form
`list_transform(items, lambda item: struct_extract(item, 'field'))` can read the
selected list element field without reading its siblings. Whole collections
retain their full shape, and ambiguous expressions use the full layout.

## Metadata trust and limits

Pruning assumes that usable statistics and filters correctly describe their
column chunks. Valid filters have no false negatives, but structurally valid
metadata supplied by an untrusted producer can still lie. Metadata validation
is not an authenticity check. Disable `EnableRowGroupPruning` when a complete
scan is required independently of optional metadata. Skipped data pages are
not decoded or validated.

Bloom filters can help equality queries when group ranges overlap, but neither
filters nor statistics guarantee a speedup. Selectivity, filter size and seek
cost affect the benefit. Retained groups still incur decoding and SQL filtering.

For host-granted paths, globs and file lists, the [local file query API](SqlFileQueries.md)
accepts the same controls through `FileQueryOptions.ParquetScan`. Group indexes
restart at zero per file. A single file relation with matching physical names,
order and declarations can prune independently in each file. Joins and mixed
schemas retain all groups so widening conversions happen before comparison.

## Selective scan measurements

The local BenchmarkDotNet equality runs on Windows x64 and .NET 10 used
8,192 ordered integers, with 1,024 per group. For `x = 42` the observer
reported seven skipped groups and one retained group. Across six repeats
of the same equality query, the full-scan means ranged from 621 to 698 µs
and pruned means from 93 to 106 µs. Managed allocations fell from about
2,368 KB to 341 KB per query. Each in-process run used two warmups and
four measured iterations. Overlapping group ranges can reduce the savings.
