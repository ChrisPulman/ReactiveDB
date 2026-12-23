# Typed vector hash join

`VectorHashJoin` is an internal Int64 inner equijoin operator over `VectorBatch<long>`.
It consumes all existing flat, dictionary, constant and sequence encodings and optional
selections through the shared typed logical reader. It does not box keys or materialize SQL rows.

The constructor snapshots non-null build keys into a hash index, retaining every logical
build row. `Read` writes `VectorJoinMatch` logical index pairs into a nonempty caller-owned
span. Pairs follow probe logical order, then build logical order. Repeated selections and
duplicate keys produce every combination; null keys do not match, including another null.
Resolve payloads using each input batch's `Physical` mapping.

Drain `Read` until it returns zero. Output capacity bounds each read, including when a
duplicate bucket exceeds capacity. The cursor resumes within that bucket. Only the returned
prefix is written. Build memory is O(build rows); read performs no allocations and output
is never buffered internally. Runtime is expected O(build rows + probe rows + emitted pairs).
The build side is bounded by its input batch, not by an independent memory quota.

Keep borrowed probe values, codes, validity and selection unchanged until draining finishes.
The single-consumer cursor is not thread safe. Cancellation is checked before building,
before reading, and for every visited row and emitted match. A read cancelled midway may
have written a prefix and advanced accordingly; discard that operation's output and cursor
when atomic cancellation is required. Cancellation before a read leaves progress intact.

This is an execution primitive; SQL planner selection is separate from it.
`VectorHashJoinTests` compare every encoding pair with a nested-loop reference across small
output boundaries. `VectorHashJoinBenchmarks` measure unique and duplicate key workloads.

## SQL equality joins

`CatalogQuery.KeyJoin` uses an adaptive index for inner, left, right and full
equality joins. It builds the index from the right input and probes it with the
left input. Non-null `int` and `long` keys share a `VectorJoinIndex<long>`.
If a key of another type is encountered, the index promotes once to a lookup
using the SQL key comparer. It copies the distinct indexed keys and retains
their row links without re-enumerating the build input. This preserves SQL key
comparison semantics for mixed and other key types. Semi and anti joins use
hash sets instead.

Null keys do not match for ordinary equality joins. For right and full joins,
unmatched right rows are emitted after probing. Null-key rows come first, followed by
non-null key buckets in first-key order, with duplicates in insertion order
within each bucket. This differs from the public batch join's right build-order
output described below. Use `ORDER BY` when a SQL result requires a specified
order.

The index holds the build side in memory. Output streaming does not bound that
memory. Cancellation is observed while building, probing and emitting rows.

## Joining asynchronous integer batches

The public `JoinIntegersAsync` extension joins two `IAsyncEnumerable<IntegerBatch>`
sources on their integer values. It returns an
`IAsyncEnumerable<ReadOnlyMemory<IntegerJoinMatch>>`:

```csharp
using ReactiveDB;

int[] readings = [42, 17, 42];
int[] devices = [17, 42];
var left = new[] { new IntegerBatch(readings, null, null) }.ToAsyncEnumerable();
var right = new[] { new IntegerBatch(devices, null, null) }.ToAsyncEnumerable();

await foreach (var batch in left.JoinIntegersAsync(
    right, IntegerJoinKind.Left, batchSize: 256, CancellationToken.None))
{
    foreach (var match in batch.Span)
    {
        // Prints 0, 1 then 1, 0 then 2, 1.
        Console.WriteLine($"{match.LeftRow}, {match.RightRow}");
    }
}
```

Each result batch contains at most `batchSize` matches and can be retained after
enumeration advances. `batchSize` must be positive. The two nullable `long` fields
of `IntegerJoinMatch` are zero-based global logical row offsets in their respective
source, counted across batches after applying each batch's selection. A repeated
selection is a separate logical row. A null offset means that side has no row;
it does not mean the row's key was null. Input batch buffers are borrowed and must
remain stable while the batch is being processed.

`IntegerJoinKind` selects the output:

| Kind | Output |
| --- | --- |
| `Inner` | Every matching left/right pair. |
| `Left` | Matching pairs and each unmatched left row with a null right offset. |
| `Right` | Matching pairs and each unmatched right row with a null left offset. |
| `Full` | Matching pairs and unmatched rows from both sides. |
| `Semi` | Each left row with at least one match, once, with a null right offset. |
| `Anti` | Each left row with no match, once, with a null right offset. |

Null keys never match, including other null keys. Duplicate non-null keys produce
all matching pairs except for `Semi`, which emits the left row only once. Matches
are emitted in left probe order, then right build order for each left row.
Unmatched right rows, when requested, follow in right build order.

The entire right source is read and indexed before the left source is probed.
The right side is held in memory and is limited by the capacity of an int-indexed
`List`; output batching does not bound build-side memory. The shared
`VectorJoinIndex` uses a compact duplicate chain and is also used by
`VectorHashJoin`. This API is independent of SQL planner selection.
