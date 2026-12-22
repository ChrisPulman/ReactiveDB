# SQLite index seeks

`SqliteSnapshot` can stream physical index records from explicit simple indexes in an immutable SQLite snapshot. `SeekIndexAsync(string indexName, IReadOnlyList<object?> key, CancellationToken cancellationToken)` matches a nonempty prefix of the declared index columns. The prefix may contain all declared columns or only the leading columns. It does not include the row locator.

`ReadIndexRangeAsync(string indexName, IReadOnlyList<object?> lower, IReadOnlyList<object?> upper, CancellationToken cancellationToken)` reads an inclusive range in index storage order. Each bound is a prefix of the declared index columns. An empty list leaves that side unbounded. The bounds may have different widths when their common prefix is equal. Prefix bounds include records matching the entire prefix.

Storage order follows the declared `ASC` or `DESC` direction of each indexed column. For example, for `(sensor ASC, tick DESC)`, a lower bound of `["a", 20]` and an upper bound of `["a", 10]` include ticks from 20 down to 10. A lower bound of `["a"]` and upper bound of `["a", 10]` is also valid. Supported collations are `BINARY`, `NOCASE` and `RTRIM`. Explicit column indexes can be partial. The cursor returns only stored entries and never evaluates the filter predicate. Expression indexes, automatic indexes and custom collations are unsupported. Schema formats before version 4 store all terms in ascending order.

Both methods return `IAsyncEnumerable<IReadOnlyList<object?>>`. Each result is a raw physical index record containing the indexed fields followed by the stored row locator. Values retain their physical SQLite storage representations of `null`, `long`, `double`, `string` and `byte[]`. Interpret the locator according to the source schema and do not treat the record as a named table row.

The methods detach their supplied keys and bounds synchronously when called, including copying any `byte[]` values. Subsequent changes to the supplied lists or arrays do not change the pending enumeration. Keep the snapshot open and immutable until enumeration completes.

For the following console example, `export.sqlite` is a consistent standalone snapshot with an explicit index named `idx_readings_sensor_tick` declared on `(sensor ASC, tick DESC)`.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using ReactiveDB;

var cancellationToken = CancellationToken.None;
await using var snapshot = await SqliteSnapshot.OpenAsync("export.sqlite", cancellationToken);

IReadOnlyList<object?> key = new object?[] { "a" };
await foreach (var record in snapshot.SeekIndexAsync("idx_readings_sensor_tick", key, cancellationToken))
{
    Console.WriteLine(string.Join(", ", record));
}

IReadOnlyList<object?> lower = new object?[] { "a", 20L };
IReadOnlyList<object?> upper = new object?[] { "a", 10L };
await foreach (var record in snapshot.ReadIndexRangeAsync("idx_readings_sensor_tick", lower, upper, cancellationToken))
{
    Console.WriteLine(string.Join(", ", record));
}
```

Use `null`, `int`, `long`, `double`, `string` or `byte[]` as input components. An `int` becomes a signed 64-bit integer. NaN is invalid. A null component matches SQL NULL in the physical index. No type affinity conversion is performed. An appended row locator is outside the declared key width.

A seek reads the catalog, then searches the relevant index pages. Unvisited subtrees are not checked for corruption. Use a separate integrity check for whole-file validation.

See [SQLite snapshots](SqliteSnapshots.md) for snapshot creation and lifetime requirements.
