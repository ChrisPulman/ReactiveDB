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
function to disable hints. `EstimatedRows` is optional nonnegative planning
metadata, not a row limit.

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
