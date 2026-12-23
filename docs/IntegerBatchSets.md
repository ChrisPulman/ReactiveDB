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
