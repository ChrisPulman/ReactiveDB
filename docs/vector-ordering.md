# Integer vector ordering

`VectorOrdering.Sort` orders all logical rows of an internal `VectorBatch<long>`.
`VectorOrdering.Top` selects the first `min(limit, batch.Count)` rows of that same
ordering. Both write physical indices into a caller-owned destination. They support
flat, masked, constant, dictionary and sequence columns, including repeated and
reordered selections. Equal values and nulls retain their input logical order.
Null placement is explicit and independent of ascending or descending direction.

Top-N keeps a maximum heap of decoded candidates, using O(N) scratch memory and
O(rows log N) comparisons; full sorting uses O(rows) scratch memory and
O(rows log rows) comparisons. Values are decoded once per logical row. Neither
operation mutates the input column or selection. Cancellation is checked before
allocation and during scanning, heap repair and output; a canceled operation may
leave a partially written destination, which callers must discard.

The destination must fit the requested result. Negative limits are rejected;
limits larger than the input are clamped, and zero produces no output.
These internal operators do not alter SQL planner dispatch.

`VectorOrderingTests` compares all directions and null placements against stable
scalar ordering across seeded encodings, sizes and top-N limits. Run the
`VectorOrderingBenchmarks` BenchmarkDotNet class to compare complete sorting with
selection of ten rows over flat, nullable, dictionary, selection and constant inputs.
