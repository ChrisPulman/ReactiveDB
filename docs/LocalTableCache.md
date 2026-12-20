# Local typed table cache

Create one cache and reuse it for repeated reads of immutable rows:

```csharp
using ReactiveDB;

var database = new Database();
var readings = new TableDefinition<long, (long Id, double Value)>("readings", static row => row.Id);
var cancellationToken = CancellationToken.None;
_ = await database.WriteAsync((transaction, token) =>
{
    token.ThrowIfCancellationRequested();
    _ = transaction.Create(readings);
    return ValueTask.CompletedTask;
}, cancellationToken);
_ = await database.WriteAsync(async (transaction, token) =>
{
    _ = await transaction.Open(readings).InsertAsync([(1L, 42.5)], token);
}, cancellationToken);
var cached = database.WithLocalCache(readings, maxSnapshots: 2, maxRows: 65_536);
var rows = await cached.ReadAllAsync(cancellationToken);
await foreach (var reading in cached.ReadAsync(cancellationToken))
{
    Console.WriteLine($"{reading.Id}: {reading.Value}");
}
```

Database-bound reads capture the latest committed snapshot at each method call. A committed write changes the immutable table index; the next read uses the new index. An in-progress read completes against its captured version. Failed writes and detached table edits cannot change cached data. For repeatable historical reads use `database.Current.WithLocalCache(readings)` or pass an explicit snapshot to `ReadAllAsync(snapshot, cancellationToken)`.

Each cache privately retains immutable arrays and table indexes, keyed by reference identity rather than database version, table name or SQL text. Independent databases with equal version numbers cannot share results. Unchanged table indexes can reuse results across unrelated commits. No SQL query results, random values, clock expressions, sequences or extension functions are cached.

Least recently used indexes are evicted when either the snapshot count or total retained row-reference count reaches its configured positive bound. Oversized tables stream directly without cache retention; `ReadAllAsync` still materializes the requested array but does not retain it. Bounds count row references, not bytes or memory held by the database, caller, concurrent operations or user row objects. Rows must follow the table's immutable-row contract. `Clear()` releases entries currently retained; reads already in flight can repopulate the cache. Drop the cache itself when its bound database or pinned snapshot is no longer needed.

Reads are thread-safe, with short locked lookup/publication sections and materialization outside the lock. Concurrent misses may temporarily materialize duplicate arrays but return the single published array. Cancellation is checked before reading, throughout copying and streaming, and at cooperative yield boundaries. Ordering is unspecified.

Run the repeated-read comparison with:

```powershell
dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*LocalTableCacheBenchmarks*'
```

The uncached case materializes a new typed list on each invocation; the warm cached case returns a retained immutable array. Both return the row count so benchmark work remains observable. BenchmarkDotNet reports throughput and managed allocations for 128 and 4096 rows. Measure on the target hardware before selecting capacity.

An example BenchmarkDotNet ShortRun on 2026-12-19 used .NET 10.0.14, Windows 11 and an Intel i7-12650H with the in-process toolchain:

| Rows | Uncached mean | Cached mean | Uncached allocation | Cached allocation |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 7.73 us | 80.05 ns | 1,728 B | 72 B |
| 4,096 | 347.40 us | 57.43 ns | 34,010 B | 72 B |

These are illustrative measurements from three measured iterations on a shared machine; confidence intervals were wide. The cached benchmark's `Task<int>` wrapper contributes its reported 72-byte allocation. The comparison demonstrates reuse of an already materialized result rather than re-enumerating the table. Reproduce this shorter measurement by appending `--job Short --inProcess` to the command above; use a longer isolated run for performance decisions.
