# Snapshot full-text index lifecycle

`FullTextIndexCatalog<TPayload>` is an immutable scoped catalog. Supply an immutable payload factory, such as an expression index constructor, which receives the retained `DatabaseSnapshot`. Include the analyzer version and all configuration in `analyzerIdentity`.

`Create` rejects duplicate ordinal scopes. `Rebuild` replaces an existing entry only in its returned catalog; an exception or null factory result leaves the original catalog intact. `Drop` returns a catalog without the scope and rejects missing scopes. Previously obtained entries retain both their source and payload after rebuild or drop. Readers can share catalogs concurrently; applications publish replacement catalogs using their own synchronization.

`IsStale` compares snapshot object identity and ordinal analyzer identity. Separate snapshots conservatively require rebuilding, even when commit numbers happen to match. Changes never update an index implicitly. The generic payload seam avoids imposing tokenizer, scoring, SQL or persistence behavior. Payload immutability is the factory caller's responsibility.
