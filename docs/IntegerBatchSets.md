# Integer batch set operations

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

IAsyncEnumerable<IntegerBatch> left = Batches(
    new IntegerBatch(new[] { 3, 0, 3, 2, 3 }, new ulong[] { 0b11101 }, null));
IAsyncEnumerable<IntegerBatch> right = Batches(
    new IntegerBatch(new[] { 3, 0, 3, 9 }, new ulong[] { 0b1101 }, null));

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

IAsyncEnumerable<IntegerSetBatch> left = Batches(new IntegerSetBatch(
    new IntegerBatch(new[] { 101, 102 }, null, new[] { 0, 1, 0 }),
    new IntegerBatch(new[] { 7, 0 }, new ulong[] { 0b01 }, new[] { 1, 0, 1 })));
IAsyncEnumerable<IntegerSetBatch> right = Batches(new IntegerSetBatch(
    new IntegerBatch(new[] { 102, 101 }, null, null),
    new IntegerBatch(new[] { 0, 7 }, new ulong[] { 0b10 }, new[] { 1, 0 })));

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

IAsyncEnumerable<IntegerSetBatch> readings = Batches(
    new IntegerSetBatch(
        new IntegerBatch(new[] { 101, 0, 102 }, new ulong[] { 0b101 }, null),
        new IntegerBatch(new[] { 21, 19, 22 }, null, null)),
    new IntegerSetBatch(
        new IntegerBatch(new[] { 101, 0, 102 }, new ulong[] { 0b101 }, null),
        new IntegerBatch(new[] { 99, 88, 77 }, null, null)));

await foreach (IntegerSetBatch batch in readings.DistinctByBatchesAsync(
    new int[] { 0 }, CancellationToken.None))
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

Unordered direct `DISTINCT` and `DISTINCT ON` queries with integer or Boolean keys can use the batch path. For example:

```sql
SELECT DISTINCT ON (device_id) device_id, reading
FROM readings
WHERE active = true;
```

The batch path processes bounded pages and retains the first encountered row for each key. Null keys are peers, so only the first row with a given null-containing key survives. Without the filter, the explain label is `scan, distinct, projection`; with it, the label is `scan, filter, distinct, projection`. An `ORDER BY` uses the row winner path instead. Grouped counts are separate aggregate operations, not this distinct path. Memory for distinct state grows with the number of distinct keys, even though pages are bounded.
