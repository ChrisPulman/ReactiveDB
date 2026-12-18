# Bound scalar execution

The internal BoundScalarFunction stores immutable declared CLR types, null policy and volatility metadata with a direct AOT-compatible delegate. It does not register names or participate in SQL dispatch.

Invoke requires an explicit cancellation token, checks arity and every non-null argument for an exact runtime type, then calls the delegate once. Strict mode skips the delegate when any argument is null; CalledOnNull passes null through. Null results are accepted. Non-null results must exactly match the return type. Nullable declarations are rejected because SQL null is represented separately from the boxed value.

Declaration arrays and invocation argument arrays are copied. Values themselves are not deep-cloned. Volatility is metadata for future planning; this callable never caches results. Invocation counts belong to caller-owned state. Implementations must provide their own thread safety.

Cancellation requested before or during execution is propagated using the supplied token. Other callback failures become a fixed error with no original exception attached, preventing argument values and callback messages from appearing in diagnostics.
