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

This is an execution primitive; SQL planner selection and outer joins are outside its scope.
`VectorHashJoinTests` compare every encoding pair with a nested-loop reference across small
output boundaries. `VectorHashJoinBenchmarks` measure unique and duplicate key workloads.
