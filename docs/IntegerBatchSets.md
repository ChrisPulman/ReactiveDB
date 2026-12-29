# Integer batch set operations

For single columns, use `IntegerSetExtensions`. For composite rows,
`IntegerSetBatchExtensions` supplies the overloads on
`IAsyncEnumerable<IntegerSetBatch>`. For example, `rows.DistinctBatchesAsync(token)`
retains the first occurrence of each complete row.

`SetBatchesAsync` combines two `IAsyncEnumerable<IntegerBatch>` streams. Choose an `IntegerSetOperation` to control whether duplicate occurrences are kept:

| Operation | Result |
| --- | --- |
| `Union` | One occurrence of each value present in either stream. |
| `UnionAll` | Every occurrence from both streams. |
| `Intersect` | One occurrence of each value present in both streams. |
| `IntersectAll` | Up to the smaller occurrence count from the two streams. |
| `Except` | One occurrence of each left value absent from the right stream. |
| `ExceptAll` | Left occurrences remaining after matching right occurrences are removed. |

The following complete program uses `IntersectAll`. Add a reference to the ReactiveDB library to the console project containing it.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

int[] leftValues = [3, 0, 3, 2, 3];
int[] rightValues = [3, 0, 3, 9];
ulong[] leftValidity = [0b11101];
ulong[] rightValidity = [0b1101];
IAsyncEnumerable<IntegerBatch> left = Batches(new IntegerBatch(leftValues, leftValidity, null));
IAsyncEnumerable<IntegerBatch> right = Batches(new IntegerBatch(rightValues, rightValidity, null));

await foreach (IntegerBatch batch in left.SetBatchesAsync(
    right, IntegerSetOperation.IntersectAll, CancellationToken.None))
{
    for (var i = 0; i < batch.Count; i++)
    {
        var physicalIndex = batch.Selection is { } selection ? selection.Span[i] : i;
        var valid = batch.Validity is not { } mask ||
            (mask.Span[physicalIndex / 64] & (1UL << (physicalIndex % 64))) != 0;
        Console.WriteLine(valid ? batch.Values.Span[physicalIndex].ToString() : "null");
    }
}

static async IAsyncEnumerable<IntegerBatch> Batches(IntegerBatch batch)
{
    await Task.CompletedTask;
    yield return batch;
}
```

The output is `3`, `null`, `3`, each on its own line. A missing validity mask means all physical values are valid; otherwise each set bit marks a valid value. The stored integer for an invalid lane is ignored. A selection, when present, supplies physical indices in logical order and may repeat an index; an empty selection has no logical lanes.

Operations preserve encounter order. Unions visit the left stream before the right stream. The other operations emit in left-stream order. Distinct operations retain the first eligible occurrence. Null is a single comparable value for these operations: nulls match nulls, and their occurrences participate in duplicate counts just like integer values. `IntersectAll` consumes one right occurrence for each emitted matching left occurrence; `ExceptAll` consumes one right occurrence for each suppressed matching left occurrence.

`Intersect`, `IntersectAll`, `Except`, and `ExceptAll` materialize right-side membership or occurrence counts before processing the left stream. The union operations do not materialize right-side counts. Output batches own compact value and validity buffers, have no selection, and contain at most 2,048 logical values. An output validity mask identifies nulls when needed.

The cancellation token is passed to stream enumeration and observed during processing. Cancellation stops enumeration with `OperationCanceledException`; callers should keep input backing buffers stable while each borrowed input batch is being processed.

## Composite IoT keys

A composite batch groups columns into logical rows. This complete console program intersects device and optional sensor identifiers, retaining matching occurrences. Add a reference to the ReactiveDB library to run it.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

int[] leftDevices = [101, 102];
int[] leftSensors = [7, 0];
int[] leftDeviceSelection = [0, 1, 0];
int[] leftSensorSelection = [1, 0, 1];
ulong[] leftValidity = [0b01];
int[] rightDevices = [102, 101];
int[] rightSensors = [0, 7];
int[] rightSensorSelection = [1, 0];
ulong[] rightValidity = [0b10];
IAsyncEnumerable<IntegerSetBatch> left = Batches(new IntegerSetBatch(
    new IntegerBatch(leftDevices, null, leftDeviceSelection),
    new IntegerBatch(leftSensors, leftValidity, leftSensorSelection)));
IAsyncEnumerable<IntegerSetBatch> right = Batches(new IntegerSetBatch(
    new IntegerBatch(rightDevices, null, null),
    new IntegerBatch(rightSensors, rightValidity, rightSensorSelection)));

await foreach (IntegerSetBatch batch in left.SetBatchesAsync(
    right, IntegerSetOperation.IntersectAll, CancellationToken.None))
{
    for (var row = 0; row < batch.Count; row++)
    {
        Console.WriteLine($"({Read(batch[0], row)}, {Read(batch[1], row)})");
    }
}

static string Read(IntegerBatch column, int row)
{
    var index = column.Selection is { } selection ? selection.Span[row] : row;
    var valid = column.Validity is not { } mask ||
        (mask.Span[index / 64] & (1UL << (index % 64))) != 0;
    return valid ? column.Values.Span[index].ToString() : "null";
}

static async IAsyncEnumerable<IntegerSetBatch> Batches(IntegerSetBatch batch)
{
    await Task.CompletedTask;
    yield return batch;
}
```

The output is `(101, null)` followed by `(102, 7)`. Both columns must have equal logical counts within a batch. Each may use its own selection to map a logical row to a physical value. Each batch must have a nonzero column count, and that count must stay consistent across both streams, including empty batches. Rows match when every corresponding column matches. Null matches null in each column. Here the right stream has only one `(101, null)`, so `IntersectAll` emits only one of the two left occurrences.

## Keep the first IoT reading per device

`DistinctByBatchesAsync` removes duplicate composite rows using the specified zero-based key column ordinals. It retains the entire first row for each key, including its payload columns. This standalone console program uses column 0 as the device ID and column 1 as the reading. Add a reference to the ReactiveDB library to run it.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

int[] devices = [101, 0, 102];
int[] firstValues = [21, 19, 22];
int[] laterValues = [99, 88, 77];
ulong[] validity = [0b101];
int[] deviceKey = [0];
IAsyncEnumerable<IntegerSetBatch> readings = Batches(
    new IntegerSetBatch(
        new IntegerBatch(devices, validity, null),
        new IntegerBatch(firstValues, null, null)),
    new IntegerSetBatch(
        new IntegerBatch(devices, validity, null),
        new IntegerBatch(laterValues, null, null)));

await foreach (IntegerSetBatch batch in readings.DistinctByBatchesAsync(
    deviceKey, CancellationToken.None))
{
    for (var row = 0; row < batch.Count; row++)
    {
        Console.WriteLine($"device={Read(batch[0], row)}, reading={Read(batch[1], row)}");
    }
}

static string Read(IntegerBatch column, int row)
{
    var index = column.Selection is { } selection ? selection.Span[row] : row;
    var valid = column.Validity is not { } mask ||
        (mask.Span[index / 64] & (1UL << (index % 64))) != 0;
    return valid ? column.Values.Span[index].ToString() : "null";
}

static async IAsyncEnumerable<IntegerSetBatch> Batches(params IntegerSetBatch[] batches)
{
    await Task.CompletedTask;
    foreach (IntegerSetBatch batch in batches)
    {
        yield return batch;
    }
}
```

The output, in order, is `device=101, reading=21`, `device=null, reading=19`, and `device=102, reading=22`. The later readings are discarded because their device keys have already appeared. Null keys compare equal to other null keys, and a composite key compares each selected column, including nulls. Rows retain their first-occurrence order across batches.

For `IAsyncEnumerable<IntegerSetBatch>`, use `DistinctByBatchesAsync(ReadOnlyMemory<int> keyColumns, CancellationToken)` to select key columns, or `DistinctBatchesAsync(CancellationToken)` to compare all columns. The latter is also available for `IAsyncEnumerable<IntegerBatch>` and compares each value, treating null as one distinct value. The key-column ordinals are snapshotted when the method is called, so subsequent changes to the supplied memory do not change the operation. Validation of an ordinal that exceeds the column count is deferred until a batch supplies its schema; this also means an empty stream cannot establish that an ordinal is too high. Keep each borrowed input batch's backing buffers stable while it is being processed. The cancellation token is passed to enumeration and observed during processing.

## SQL distinct

Unordered `DISTINCT` and `DISTINCT ON` queries with direct integer, Boolean, `DOUBLE`, or ordinal `TEXT`/`VARCHAR` keys can use the batch path. A key may consist of a single `DOUBLE` column or combine `DOUBLE` with the other supported types. For example, an IoT readings table can have an integer `device_id`, a `VARCHAR` `sensor_name`, a Boolean `active`, and a `reading` payload.

```sql
SELECT DISTINCT ON (device_id, sensor_name, active)
       device_id, sensor_name, active, reading
FROM readings
WHERE device_id > 0;
```

This keeps the first encountered reading for each combination of device, sensor name, and active state. Ordinary `SELECT DISTINCT device_id, sensor_name, active FROM readings` compares all three projected columns. Text keys use ordinal, case-sensitive equality so `temperature` and `Temperature` are different keys. Null keys are peers, so only the first row with a given null-containing key survives.

Direct `DOUBLE` keys use the SQL numeric grouping equality implemented by `SqlDoubleGroupKey` for both single and mixed keys. Positive and negative zero compare equal, as do NaN values. Values within the decimal range compare through decimal conversion except for tiny values, which use floating-point comparison. Values outside that range also use floating-point comparison. When equal keys have different IEEE representations, the result retains the original bits from the first encountered row.

Arithmetic can supply keys and projected values. For example, the following query compares a signed device remainder and a sensor name as a pair.

```sql
SELECT DISTINCT device_id % 16 AS bucket, sensor_name
FROM readings;
```

The plan reuses a projected calculation when it also supplies a key. A calculated output changes the final operator to `computed projection`. A key is read before applying the offset. For `DISTINCT ON`, an integer overflow confined to the payload of a duplicate or skipped winner does not fail the query. Overflow in a consumed key or returned payload still raises an error.

The batch path processes bounded pages. For direct projections without a filter, the explain label is `scan, distinct, projection`. With a filter, the label is `scan, filter, distinct, projection`. Explicit collations use the existing row path so that their comparison semantics are preserved. Grouped counts use separate aggregate operations. For unordered scans, membership grows with the number of distinct keys across pages.

### Ordered winner pages

Use an explicit order to retrieve the newest reading for each device. A unique secondary order term makes the choice deterministic when timestamps match.

```sql
SELECT DISTINCT ON (device_id) device_id, recorded_at, reading
FROM readings
ORDER BY recorded_at DESC NULLS LAST, reading_id DESC
LIMIT 32 OFFSET 8;
```

The ordered path must inspect every qualifying reading. With optimizations enabled, this query retains at most 40 distinct representatives and sorts those winners before skipping eight. For readings arriving in improving order, a circular buffer tracks the worst retained representative and replaces it in constant time on average. If the sequence breaks, the same storage becomes an indexed binary heap. The transition can move the retained rows once. Subsequent improvements take logarithmic time in the page capacity. A later reading can replace an earlier winner or bring an evicted device back into the page. Equal order terms favor the earlier input row.

`FETCH ... WITH TIES` needs every peer at the boundary, so it retains all winners. Full retention also applies without a limit, when the requested limit plus offset reaches the signed 32-bit maximum, or with optimizations disabled. This bound covers winner state only. It does not bound memory used by upstream operations such as joins.

Decimal conversion precision can vary across runtimes. In local checks, .NET 10.0.14 converted both `1.0` and `1.0000000000000002` to decimal one. .NET 11.0.0 retained the difference. The scan follows the scalar SQL comparison on the current runtime. For consistent sensor grouping across these runtimes, use a fixed-scale integer key such as a measurement in microvolts.

For composite keys the scan keeps a set of floating-point representatives. After 64 representatives, a 512-entry cache accelerates exact repeats. Cache collisions fall back to the full set. Clearing an entry cannot change which values compare equal.

A single text key uses an ordinal string set. Composite keys share one dictionary of text values for each enumeration. The dictionary assigns each distinct string an integer identifier. A separate validity bit distinguishes null from every identifier. The dictionary and key index remain in memory for the life of that enumeration.

### Mixed-key benchmark

[`IntegerSetTextLaneBenchmarks`](../benchmarks/ReactiveDB.Benchmarks/IntegerSetTextLaneBenchmarks.cs) compares the membership checks on 4,097 input rows with 97 distinct keys. The columns alternate between nullable strings and nullable integers. The table shows median time and managed bytes allocated per pass for 31 local Release measurements on Windows x64 with tiered compilation disabled, following 10 warmup passes.

| Columns | Structural keys | Encoded keys | Structural bytes | Encoded bytes |
| --- | ---: | ---: | ---: | ---: |
| 2 | 518.2 µs | 290.6 µs | 99,336 | 20,536 |
| 4 | 882.3 µs | 609.8 µs | 185,048 | 26,856 |

These measurements exclude SQL parsing, storage access and result projection. Higher text cardinality increases the cost of retaining identifiers.

### DOUBLE membership benchmark

[`IntegerSetDoubleLaneBenchmarks`](../benchmarks/ReactiveDB.Benchmarks/IntegerSetDoubleLaneBenchmarks.cs) uses the same 4,097-row, 97-key measurement protocol with nullable DOUBLE columns, signed zeros and multiple NaN encodings. Both paths use the SQL numeric grouping comparison.

| Columns | Structural keys | Batch keys | Structural bytes | Batch bytes |
| --- | ---: | ---: | ---: | ---: |
| 1 | 398.0 µs | 222.4 µs | 110,696 | 7,712 |
| 2 | 662.9 µs | 386.3 µs | 208,776 | 27,424 |
| 4 | 1,001.5 µs | 975.4 µs | 404,936 | 36,848 |

The four-column time difference is small. The allocation reduction was larger across all three widths. The workload has frequent repeats and does not predict throughput for a stream of unique readings.

### End-to-end SQL benchmark

[`IntegerSetDistinctSqlBenchmarks`](../benchmarks/ReactiveDB.Benchmarks/IntegerSetDistinctSqlBenchmarks.cs) inserts 65,536 readings into an in-memory database before timing. The filtered query keeps the first payload per nonnegative device and returns 129 rows. The pair query returns 4,644 distinct device and channel combinations. The calculated query groups signed device remainders with channel keys and returns 576 rows. Setup compares every output column in order across all three paths.

The measurements below include SQL binding, scanning and result materialization. Each entry is a median of 21 local Windows x64 Release runs after five warmups per path. The driver rotated the execution order with tiered compilation disabled and measured process-wide managed allocations. Batch scalar and vector modes allocated the same number of bytes for these queries.

| Framework | Query | Row | Batch scalar | Batch vector | Row bytes | Batch bytes |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| .NET 10 | Filtered `DISTINCT ON` | 49.149 ms | 40.669 ms | 38.249 ms | 55,600 | 54,256 |
| .NET 10 | Pair `DISTINCT` | 76.402 ms | 52.549 ms | 50.645 ms | 1,150,488 | 1,078,912 |
| .NET 10 | Calculated `DISTINCT` | 46.170 ms | 32.241 ms | 28.261 ms | 1,590,872 | 152,192 |
| .NET 11 | Filtered `DISTINCT ON` | 31.698 ms | 24.966 ms | 24.391 ms | 55,568 | 56,768 |
| .NET 11 | Pair `DISTINCT` | 39.097 ms | 29.116 ms | 23.863 ms | 1,150,472 | 1,081,480 |
| .NET 11 | Calculated `DISTINCT` | 41.255 ms | 26.267 ms | 29.960 ms | 1,590,840 | 154,744 |

Both batch modes ran faster than row execution in these samples. For the calculated keys the batch paths reduced managed allocations by about 90%. Batch scalar was faster than batch vector on .NET 11 for this query. The filtered .NET 11 query allocated 1,200 additional bytes per pass. Allocation savings from the membership microbenchmarks above are only one part of the overall cost.

### Ordered page benchmark

The same benchmark fixture selects the first 32 distinct device and channel winners after skipping eight. It orders by the increasing integer payload. Ascending order rejects most late arrivals. Descending order continually replaces older readings. The bounded path retains 40 winners in both cases, compared with 4,644 for full retention. Both optimized modes use the same ordered winner algorithm.

These medians follow the 21-run protocol above in a separate run on Windows x64. Setup compared all returned values against full retention.

| Framework | Order | Full retention | Bounded scalar | Bounded vector | Full bytes | Bounded bytes |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| .NET 10 | Ascending | 42.944 ms | 25.164 ms | 24.138 ms | 1,344,024 | 47,544 |
| .NET 10 | Descending | 52.806 ms | 55.560 ms | 51.873 ms | 1,344,024 | 47,544 |
| .NET 11 | Ascending | 44.918 ms | 25.857 ms | 24.967 ms | 1,344,104 | 47,504 |
| .NET 11 | Descending | 48.059 ms | 49.826 ms | 52.321 ms | 1,344,104 | 47,504 |

The bounded path allocated about 96% fewer managed bytes. Ascending queries finished faster in both modes. Descending timings varied between runs, with the .NET 11 vector setting about 9% slower in the table above. The result supports a memory saving for this workload. It does not establish a consistent speed advantage when most arrivals displace a winner.

### Percentage pages

The query below returns 464 rows from 4,644 distinct pairs. The offset changes which rows are returned. It does not reduce the population used to calculate the percentage.

```sql
SELECT DISTINCT device, channel FROM readings LIMIT 10% OFFSET 4000;
```

The percentage stage still counts all 4,644 pairs. It buffers only the last 644 rows, and the scan can now eliminate repeated pairs in batches. The benchmark used the 65,536 readings and 21-run protocol above. The baseline used the previous percentage implementation with optimizations enabled. Both versions checked the ordered output against scalar execution.

| Framework | Previous median | New median | Previous bytes | New bytes |
| --- | ---: | ---: | ---: | ---: |
| .NET 10 | 30.168 ms | 27.698 ms | 1,079,168 | 949,824 |
| .NET 11 | 38.377 ms | 43.868 ms | 1,079,152 | 952,392 |

Managed allocations fell by about 12% in both runs. Timings moved in opposite directions, so these measurements do not establish a consistent throughput improvement.
