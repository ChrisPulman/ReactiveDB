# Borrowed nullable integer batches

IntegerBatch wraps ReadOnlyMemory<int> without copying. Its optional ulong validity
mask addresses physical values: bit index % 64 in word index / 64 is one for a
valid lane. The mask must cover the full physical column. An absent mask means
all values are valid.

An absent selection visits every physical value. A present empty selection visits
none. Selection indices address physical values and may repeat; each occurrence
counts independently when its physical validity bit is set. Invalid indices are
rejected. Keep all backing memory stable until reduction completes.

Call ReduceIntegersAsync(CancellationToken) on IAsyncEnumerable<IntegerBatch>.
It returns the existing IntegerBatchReduction with exact Int128 sum, valid count,
and null extrema for empty or all-null input. Contiguous all-valid batches share
the vector reduction path. Selected or masked batches read lanes directly without
allocating gathered arrays. Cancellation is checked during processing as well as
enumeration.
