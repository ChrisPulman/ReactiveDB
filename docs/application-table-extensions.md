# Application table extensions

An application can register a table function with an in-memory `Database` at
construction and activate its extension with `LOAD`. The reader supplies async
batches of rows. This standalone example ignores the optional scan hints and
lets the SQL engine apply the filter and projection:

```csharp
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var readings = new ApplicationTableFunction(
    "app_readings",
    [typeof(int), typeof(string)],
    [new ApplicationTableColumn("id", typeof(int)),
     new ApplicationTableColumn("value", typeof(int))],
    ReadAsync);
var sensors = new ApplicationTableExtension("sensors", "1.0.0", [readings]);
var database = new Database([], [sensors]);
await database.ExecuteSqlAsync("LOAD sensors", CancellationToken.None);

await foreach (var row in database.Current.QuerySql(
    "SELECT id FROM app_readings(1, 'x') WHERE id >= 2 AND value < 10",
    CancellationToken.None))
{
    Console.WriteLine(row["id"]);
}
// Prints 2 and 3.

static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(
    ApplicationTableScan scan,
    [EnumeratorCancellation] CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    await Task.Yield();
    yield return new object?[][]
    {
        [1, 12],
        [2, 5],
        [3, 7],
    };
}
```

`INSTALL sensors` records installation, while `LOAD sensors` makes the
functions available. Registration is fixed when the database is constructed.
Separate database instances have separate activation scopes. The function and
column names are case-insensitive simple ASCII SQL identifiers, and function
names start with `app_`. Arguments are positional SQL primitive literals.
Declared arguments and columns support exact `int`, `long`, `double`,
`decimal`, `bool` and `string` CLR types. SQL NULL is allowed. Registration
errors raise `ArgumentException`, and invalid SQL arity, literal or argument
type raises `FormatException`.

## Schemas that depend on arguments

Pass an `ApplicationTableBinder` instead of columns and a reader when the
arguments determine the columns. The binder validates the arguments and
returns the schema, an estimate and the reader of that call:

```csharp
using System.Runtime.CompilerServices;
using ReactiveDB;

var wide = new ApplicationTableFunction("app_wide", [typeof(int)], (arguments, token) =>
{
    var count = arguments[0] as int? ?? 0;
    if (count < 1)
    {
        throw new FormatException("app_wide needs a positive column count.");
    }

    var columns = Enumerable.Range(0, count).Select(i => new ApplicationTableColumn($"c{i}", typeof(int)));
    return new ApplicationTableBinding(columns, ReadWideAsync) { EstimatedRows = 1 };
});
var database = new Database([], [new ApplicationTableExtension("shapes", "1.0.0", [wide])]);
await database.ExecuteSqlAsync("LOAD shapes", CancellationToken.None);

await foreach (var row in database.Current.QuerySql("SELECT c1 FROM app_wide(3)", CancellationToken.None))
{
    Console.WriteLine(row["c1"]);
}
// Prints 1.

static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadWideAsync(
    ApplicationTableScan scan,
    [EnumeratorCancellation] CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    await Task.Yield();
    var count = scan.Arguments[0] as int? ?? 0;
    yield return [Enumerable.Range(0, count).Select(i => (object?)i).ToArray()];
}
```

The schema stays the same for the statement. The binder can run more than once,
so it must not have side effects. The message of a `FormatException` reaches the
SQL caller. Messages of all other exceptions are removed. The arguments must be
literals: a call that takes its arguments from another table in a lateral join
is refused, because its columns would change from row to row.

## Partitions

`ApplicationTablePartitions.CreateReader` reads partitions in parallel. Derive
the shared state from `ApplicationTablePartitionedScan` and the local state of
one partition from `ApplicationTablePartition`. `ReadAsync` returns the next
batch, or null at the end. An empty batch does not end a partition.

The engine never makes two calls to the same partition at the same time. It
disposes every opened partition and then the shared state after completion, an
early stop, a failure or a cancellation. The row order depends on the partitions
and not on timing. At most `maximumParallelism` partitions are open. If the
estimate fits in one batch, the scan opens one partition at a time.

The estimate does not change the join order. The engine joins in the written order.

## Reader and scan hints

Each invocation receives an `ApplicationTableScan` and a cancellation token.
`Arguments` contains the evaluated arguments. `Projection` lists zero-based
column ordinals in ascending order, including columns required by filters.
`Filters` may contain simple comparisons of an integer or string column and
a literal, combined with AND. Hints stop at the first unsupported comparison
so a later hint cannot hide an earlier expression error. Each filter carries a zero-based column ordinal,
operator and value. `Limit` is an optional row limit. A reader can ignore all
of these hints and return the full source. If it applies a filter or limit, it
must preserve every row that could satisfy the SQL query. The engine always
applies the complete query predicate itself.

Hints are advisory and only supplied where supported. Complex queries can
disable pushdown. In particular, a limit hint is not supplied with filters,
ordering, joins, aggregates or offsets. Set `EnablePushdown = false` on the
function to disable hints. `EstimatedRows` is an optional nonnegative
estimate, not a row limit. A reader finds it in `ApplicationTableScan.EstimatedRows`,
and `EXPLAIN` reports it as `scan_estimated_rows` with the source `declared`.

Every returned row must have the full declared schema width, even when only
some columns were requested. Unrequested slots may be null. Non-null values
must have the exact declared CLR type. An invalid row width or value type raises
`InvalidOperationException`. Each batch contains at most
`ApplicationTableFunction.MaximumBatchSize` (1024) rows. Empty batches are
allowed, and completion of the async sequence ends the scan.

Readers are trusted application code. Honor the supplied cancellation token
and release streams, connections and other resources in an async iterator's
`finally` block or with `using`/`await using`. The engine disposes the async
enumerator when enumeration finishes or stops early. A reader should not rely
on consuming the entire sequence. Registration does not grant file or network
access, load assemblies or persist delegates. The application owns the
reader's resources and access policy.
