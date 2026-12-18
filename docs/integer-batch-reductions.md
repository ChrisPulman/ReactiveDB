# Integer batch reductions

`batches.ReduceIntegersAsync(cancellationToken)` consumes asynchronous `ReadOnlyMemory<int>` batches once. The result contains an exact Int128 sum, checked Int64 count, and nullable minimum and maximum. Empty streams and empty batches contribute no elements; their sum and count are zero and extrema are null. A null source throws ArgumentNullException. Default memory is an empty batch, not a null integer.

Full vector blocks use System.Numerics.Vector widening to Int64 before summation, with SIMD minimum and maximum and scalar tails. Cancellation is checked before enumeration and during each block or scalar element. Memory must remain stable while its batch is being consumed.

The vector operations follow the [System.Numerics.Vector API](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.vector).
