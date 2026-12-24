# Integer row windows

`IntegerWindowExtensions` computes bounded inclusive ROWS windows over
`IntegerBatch` values. This is an explicit managed API. Calling it does not
enable SQL window lowering or change how SQL queries choose an execution path.

`batch.WriteWindows(preceding, following, destination)` writes one
`IntegerWindow` per logical row into a caller-owned span. A larger destination
is permitted and its suffix is left unchanged. A shorter destination raises
`ArgumentException`.

`batches.WindowsAsync(preceding, following, cancellationToken)` returns a cold
asynchronous sequence spanning all input batches. Each enumeration starts a
new traversal. Windows cross batch boundaries and are trimmed at the beginning
and end of the complete input stream.

| Result member | Meaning |
| --- | --- |
| `RowCount` | Logical rows in the trimmed window, including nulls |
| `Count` | Valid values in the window |
| `Sum` | Nullable `long` sum |
| `Minimum` and `Maximum` | Nullable integer extrema |
| `Average` | Nullable `double` average of valid values |

Nulls occupy positions in a window but do not contribute to its statistics.
An all-null window has a positive `RowCount`, zero `Count` and null sum,
extrema and average. Logical order follows `IntegerBatch.Selection` when
provided, including repeated selected positions. Validity is read from the
physical lanes. A default batch is empty.

## Example

The middle physical lane below is null. The middle output window covers all
three logical rows and has two valid values, sum 40 and average 20.

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

int[] values = [10, 20, 30];
ulong[] validity = [0b101UL];
var batch = new IntegerBatch(values, validity, null);
var destination = new IntegerWindow[batch.Count];
batch.WriteWindows(1, 1, destination);
Console.WriteLine(destination[1].Average);

await foreach (var window in Input(batch).WindowsAsync(1, 1, CancellationToken.None))
{
    Console.WriteLine($"{window.RowCount} rows, {window.Count} valid, sum {window.Sum}");
}

static async IAsyncEnumerable<IntegerBatch> Input(IntegerBatch batch)
{
    await Task.CompletedTask;
    yield return batch;
}
```

## Bounds and lifetimes

`preceding` and `following` must be nonnegative. Their inclusive width
`preceding + following + 1` must not exceed `Array.MaxLength`. Invalid bounds
raise `ArgumentOutOfRangeException`, with the width failure attributed to
`following`. A null asynchronous source raises `ArgumentNullException`.
Arguments are validated when the API is called.

The implementation maintains two monotone queues for the extrema and a
running sum and count. Each valid row enters each queue once and leaves at
most once. Total work is linear in logical rows. One pooled array grows with
the observed frame size, so a wide bound on a short stream stays inexpensive.

The asynchronous reader buffers the values needed for future windows and does
not prefetch beyond the requested following rows. It consumes borrowed batch
values before advancing the producer, so producers may reuse their buffers
after `MoveNextAsync` advances. Cancellation is checked before input batches,
logical rows and tail output, and the linked token is forwarded to the source.
Dispose an enumeration early to release its buffered state and source iterator.

The synchronous API processes one batch only. Use the asynchronous API when
windows must span multiple batches. Neither API returns borrowed input buffers
inside `IntegerWindow` results.
