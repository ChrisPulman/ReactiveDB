# Join cancellation

Async hash joins poll cancellation while building the right index, probing even when no rows match, expanding duplicate buckets, and scanning unmatched right buckets. Cancellation in the final build row is observed before an empty result completes.

Lateral joins check again after user predicates and dependent stream completion. Positional joins check after advancing either input. Ordered joins poll while examining a partition and during sorting; cancellation inside the comparison preserves `OperationCanceledException` rather than leaking a sorting wrapper exception.

Cancellation is cooperative: user callbacks and input enumerators must themselves cooperate to interrupt a blocking call. Consumers may supply a separate enumeration token; the async iterator combines it with the operator token.

The polling contract follows [the .NET cancellation guidance](https://learn.microsoft.com/en-us/dotnet/standard/threading/how-to-listen-for-cancellation-requests-by-polling). Deterministic tests cancel from input completion and callbacks, without timing or sleeps.
