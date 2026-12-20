# Nested Parquet projection pruning

A direct stream query such as `SELECT profile.address.city FROM read_parquet('input')`
reads only the selected subtree's physical column chunks. Siblings such as
`profile.address.postcode` and unrelated root fields are not read or decoded.
`parquet_scan('input')` uses the same path.

The projected schema retains every selected ancestor and its original definition
and repetition levels, preserving null structs and null scalar values. Selecting
an entire struct, list or map retains all of that subtree's leaves, including
collection wrappers and validation. The input stream remains caller owned.

This optimization recognizes one unquoted identifier path with no other clauses.
Predicates, expressions, aliases, multiple selections, stars, ambiguous paths and
traversal through annotated collections use the complete reader and ordinary SQL
binding. Schema and row group dimensions are still validated. Unselected page
bodies are not decoded or checked for corruption during a projected read; use
`Parquet.ReadAsync` to materialize and validate all physical columns.

`ParquetNestedProjectionTests` records physical read ranges and checks selected
and skipped chunks, null ancestors, whole subtrees and conservative fallbacks.
`ParquetNestedProjectionBenchmarks` compares direct `g.x` projection with the
equivalent parenthesized expression over 1,024 rows with a wide sibling payload.
