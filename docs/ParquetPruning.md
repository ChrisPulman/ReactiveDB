# Parquet row-group pruning

Stream-bound Parquet queries can skip a row group only when footer statistics
prove that its rows cannot satisfy the predicate. The full SQL predicate still
filters every row decoded from retained groups.

```csharp
using ReactiveDB;

await using var stream = File.OpenRead("readings.parquet");
await foreach (var row in stream.QueryParquetAsync(
    "SELECT x FROM read_parquet('input') WHERE x BETWEEN 10 AND 50",
    null,
    new ParquetScanOptions
    {
        EnableRowGroupPruning = true,
        RowGroupVisited = (index, skipped) => Console.WriteLine($"{index}: {skipped}")
    },
    CancellationToken.None))
{
    Console.WriteLine(row["x"]);
}
```

The second argument supplies optional read limits. Pruning defaults to enabled.
Set `EnableRowGroupPruning = false` to compare against a full scan.
`RowGroupVisited` reports the zero-based row-group index and whether it was
skipped. A retained group may still produce no result rows.

Supported predicates combine signed-integer comparisons (`=`, `!=`, `<>`, `<`,
`<=`, `>`, `>=`) with `AND`, `OR`, `NOT`, parentheses, `BETWEEN` and `IN`.
Comparisons may place the integer literal before the column, such as `10 < x`.
An OR keeps a group if either branch could match. Negation applies to each
comparison before exclusion, so a mixed group can satisfy both a comparison
and its opposite on different rows.

The writer records exact minimum and maximum values for flat signed INT32
and INT64 columns. It omits bounds for all-null groups. The reader checks
column ordering, physical type, path, encoded width and bounds before use.

Missing, malformed or unusable bounds retain the group. Unsupported column
types, expressions, literals, query shapes or predicate complexity also fall
back to reading data. Statistics are used only when the physical signed-integer
representation and ordering are suitable; they are not treated as arbitrary
SQL values. Null-only groups without usable bounds remain readable. Pruning
does not replace decoding validation or guarantee that every nonmatching group
will be skipped. Bloom-driven SQL pruning is outside this contract.

This API covers a caller-supplied stream bound as `'input'`. The separate
[local file query API](SqlFileQueries.md) supports host-granted paths, globs and
file lists, but this document makes no claim that multi-file scans perform
row-group pruning or expose these stream scan options.

## Selective scan measurements

The local BenchmarkDotNet equality runs on Windows x64 and .NET 10 used
8,192 ordered integers, with 1,024 per group. For `x = 42` the observer
reported seven skipped groups and one retained group. Across six repeats
of the same equality query, the full-scan means ranged from 621 to 698 µs
and pruned means from 93 to 106 µs. Managed allocations fell from about
2,368 KB to 341 KB per query. Each in-process run used two warmups and
four measured iterations. Overlapping group ranges can reduce the savings.
