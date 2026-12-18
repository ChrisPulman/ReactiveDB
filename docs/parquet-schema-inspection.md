# Schema inspection

Use `Parquet.ReadSchemaAsync(stream, cancellationToken)` to inspect nested footer schema without decoding data pages. Results follow preorder, including the root at depth zero. Paths contain component names and exclude the root name, preserving names containing dots. ChildCount counts immediate children. Optional fields remain null when absent; numeric type identifiers preserve format values. LogicalType identifies the logical union member. The returned collection and paths are read-only. The caller retains stream ownership; stream position may change.
