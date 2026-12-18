# Static extension command dispatch

The internal dispatcher belongs to one database scope. It validates one registry plan and passes that same immutable plan to its lifecycle. SQL names normalize to invariant lowercase and use ordinal registry identities.

INSTALL records installation without invoking a factory. LOAD awaits activation of the selected service and its dependencies before publishing them atomically. INSTALL AND LOAD combines both operations. Repeated and FORCE requests retain existing loaded instances, because static code cannot be replaced dynamically. Cancellation before publication rolls back staged services.

TryExecuteAsync returns false for unrelated SQL. Unknown identifiers fail without changing state. Repository, version, path and URL forms are rejected by the command parser. This component does not attach itself to Database or the general SQL parser.

EXT-01, EXT-02 and EXT-03 tests cover command behavior, isolation, awaited activation and cancellation. StaticExtensionCommandDispatcherBenchmarks.Load materializes the published service count.
