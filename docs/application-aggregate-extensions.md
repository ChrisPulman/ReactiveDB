# Application aggregate extensions

Pass aggregate bundles as the third argument to the in-memory `Database`
constructor. Each bundle snapshots its functions. Export names start with
`app_` and must be unique across scalar, table and aggregate bundles, ignoring
case. Construction validates the whole registration before publication.
`LOAD` activates a bundle for one database. Query `reactivedb_functions()`
to inspect its declared argument types, result type and stability.

This sum returns SQL null when no qualifying input is non-null.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

var sum = ApplicationAggregateFunction.Create(
    "app_sum",
    ([typeof(long)], typeof(long)),
    static () => new SumState(),
    static (state, values, _) => state.Add((long)values[0]!),
    static (left, right, _) => left.Add(right.Value!.Value),
    static (state, _) => state.Value,
    (ScalarNullHandling.Strict, ScalarVolatility.Immutable));
var extension = new ApplicationAggregateExtension("totals", "1.0.0", [sum]);
var db = new Database([], [], [extension]);
await db.ExecuteSqlAsync("LOAD totals", CancellationToken.None);
await foreach (var row in db.Current.QuerySql(
    "SELECT app_sum(i) FILTER (WHERE i > 1) AS s FROM range(5) r(i)",
    CancellationToken.None))
{
    Console.WriteLine(row["s"]);
}

sealed class SumState : IDisposable
{
    public long? Value { get; private set; }
    public void Add(long value) => Value = checked((Value ?? 0) + value);
    public void Dispose() { }
}
```

The result is 9. The engine evaluates the filter before reading arguments.
Strict mode skips rows containing null. `CalledOnNull` passes nulls to the
callback. Non-null inputs and results must match their declared CLR types
exactly. Supported types are `int`, `long`, `double`, `decimal`, `bool` and
`string`. The result may always be null.

Return a fresh disposable object from each factory call. The row engine
combines consecutive partitions in scan order. Merge must append the right
partition to the left, give the same result as processing those rows directly
and be associative over the supported input domain. For example, the sum
above assumes every partial sum fits in a signed 64-bit integer. Do not
retain the input span or the right state. Honor cancellation in long callbacks.
Finish returns a detached value even for an empty group. The engine owns
disposal on success, failure, cancellation and early enumeration disposal.

Grouped and global calls accept `ALL` and `FILTER`. Binding rejects aggregate
`DISTINCT`, argument `ORDER BY` and window expressions in the same projection.
Use a derived table to window completed results. Application states have no
spill format. A finite `query_memory_bytes` rejects the reduction before any
factory runs. Registrations and states are transient.
