# Asynchronous service leases

The internal AsyncServiceLeaseManager<T> owns an immutable service and a Func<T, ValueTask> cleanup callback. Acquire returns an execution lease with a Service property. Hold this lease for the complete statement execution and asynchronous enumeration, including suspended MoveNextAsync calls.

DisposeAsync retires the owner: subsequent acquisitions throw ObjectDisposedException. Existing readers remain valid until they release their leases. The last release starts cleanup exactly once; retirement awaits that cleanup without blocking a thread. Duplicate releases share completion and never decrement twice. Cleanup failures fault the retirement and final-release tasks separately from statement results.

No database lifecycle or SQL integration is installed by this component. Consumers must release leases in finally or await using and observe retirement completion. Cleanup callbacks must not await retirement of their own owner.

The implementation follows the asynchronous containment guidance in [Microsoft's asynchronous disposal documentation](https://learn.microsoft.com/dotnet/standard/garbage-collection/implementing-disposeasync). It additionally shares completion between concurrent disposal callers so all interested owners can observe cleanup failure.
