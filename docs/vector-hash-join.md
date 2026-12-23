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

## Joining asynchronous integer batches

The public `JoinIntegersAsync` extension joins two `IAsyncEnumerable<IntegerBatch>`
sources on their integer values. It returns an
`IAsyncEnumerable<ReadOnlyMemory<IntegerJoinMatch>>`:

```csharp
IAsyncEnumerable<ReadOnlyMemory<IntegerJoinMatch>> matches = left.JoinIntegersAsync(
    right, IntegerJoinKind.Left, batchSize: 256, cancellationToken);

await foreach (var batch in matches.WithCancellation(cancellationToken))
{
    foreach (var match in batch.Span)
    {
        // Look up payloads by match.LeftRow and match.RightRow when present.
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
