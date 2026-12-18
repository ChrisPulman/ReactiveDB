# Statement extension bindings

A SQL statement captures the database's published immutable spatial service when binding starts. Installing a module does not make its functions visible; loading it publishes the service for subsequent statements. Independent databases retain independent activation state.

The captured service passes explicitly through catalog and view expansion, nested query scopes, deferred schema discovery and scalar bindings. Repeated or concurrent enumerations retain that same activation snapshot and allocate independent scope buffers. Transactions share their database's extension owner across committed table versions.

Private scalar scopes receive the capability after wildcard expansion under an identifier containing a NUL character, which SQL identifiers cannot spell. It cannot add a visible column or be enabled by declaring a similarly named SQL column. Spatial functions retain their existing signature and null validation.

This binding layer is internal; database configuration and module lifetime ownership supply the activation dispatcher. The `StatementActivationBenchmarks.Project` benchmark materializes the actual coordinate results through a CTE.
