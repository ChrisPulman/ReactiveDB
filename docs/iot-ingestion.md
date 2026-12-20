# Typed telemetry ingestion

Create a typed table first and share one ingestion instance between concurrent clients:

```csharp example: telemetry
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

await using var ingestion = new IoTIngestion<long, (long Id, double Value)>(database, readings,
    capacity: 4096, batchSize: 256, maxDelay: TimeSpan.FromMilliseconds(10));
long publishedVersion = await ingestion.InsertAsync((1L, 42.5), cancellationToken);
```

Both `Database` and `DatabaseFile` constructors use their existing transaction publication path. Rows must be immutable. File tables require the usual source-generated `DatabaseSchema` registration. Dispose ingestion before closing its database; disposal closes admission and drains admitted rows. The ingestion instance does not own the database.

The queue waits for space instead of dropping data. It retains at most `capacity` queued rows plus `batchSize` active rows; blocked callers retain their own rows, so applications should also bound producer concurrency and individual row sizes. Batches close at the row limit or collection deadline measured after the first dequeue. This bounds collection time, not total admission or storage latency.

The token cancels admission only. Once admission succeeds, the caller always observes publication or failure, even if its token is subsequently canceled. Each successful result is the published version, shared by the other rows of that batch. File acknowledgements include the existing stable-storage barriers and platform durability guarantees in [durability.md](durability.md).

Policy is insert-only: duplicate keys, invalid rows, missing tables, external concurrent write conflicts and storage errors fail every row in that atomic batch. No callbacks or failed batches are replayed. Later batches continue using fresh snapshots. Other ingestion instances or direct writes can conflict; share one ingestion instance for serialization. An indeterminate file publication error requires disposal, reopen and application reconciliation before resubmission. Exactly-once delivery across client crashes requires application sequence identifiers and reconciliation.

`IoTIngestionBenchmarks` compares 1,024 existing per-row transactions with the same typed inserts using sixteen concurrent clients and batches of sixteen. Run BenchmarkDotNet with `--filter '*IoTIngestionBenchmarks*'`; evaluate both allocation and elapsed time on the target machine. Batching reduces publication count but includes queue scheduling and collection latency, so small in-memory workloads may be slower.

Measured on 2026-12-19 using .NET 10.0.14, Windows 11, Intel Core i7-12650H, `DOTNET_PROCESSOR_COUNT=3`, and BenchmarkDotNet 0.15.8 with `--job short --inProcess`:

| Path (1,024 rows) | Mean | Allocated |
| --- | ---: | ---: |
| Existing per-row writes | 1.154 ms | 1,884.76 KB |
| Sixteen clients with bounded batching | 1.226 ms | 511.51 KB |

This shared-host short run reduced managed allocation by about 73%, while the observed mean time was about 6% higher. The 99.9% confidence margins were approximately 1.08 ms for both paths; this is an illustrative allocation comparison, not evidence of a throughput gain. File-backed throughput was not measured. Run longer isolated measurements with representative row sizes and storage before choosing bounds.

## Read committed telemetry locally

Continuing the example above, create a [local table cache](LocalTableCache.md) once per table on an open `DatabaseFile` or `Database`. Use the same instance for repeated reads.

```csharp continue: telemetry
var cache = database.WithLocalCache(readings, maxSnapshots: 2, maxRows: 65_536);
var before = database.Current;
long version = await ingestion.InsertAsync((2L, 43.5), cancellationToken);
var currentRows = await cache.ReadAllAsync(cancellationToken);
var previousRows = await cache.ReadAllAsync(before, cancellationToken);
```

The acknowledgement means the batch was published. A new read may also see later commits. Pass an explicit snapshot to pin a view. A failed batch publishes no new table version. After closing and reopening a file, bind a new cache to the reopened handle. The cache is in memory and its contents do not replace durable storage.
