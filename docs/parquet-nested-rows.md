# Nested Parquet row reconstruction

`ParquetNestedRows.Create` is an internal component for complete row groups. It consumes validated preorder schema rows and physical leaf columns in plan order. `ParquetDecodedLeaf` has one nullable value per repetition/definition pair, matching the nested page decoder contract. It does not read pages or expose a public query API.

The component validates row boundaries, presence markers, scalar value counts and sibling ancestor presence. Repeated descendants are partitioned at their own repetition depth before siblings are joined. This keeps unequal nested child cardinalities aligned without pairing unrelated elements. Inconsistent sibling element counts fail with `FormatException`.

Structs use the existing read-only ordered SQL struct carrier with exact field names; repeated fields and LIST values use immutable sequences. Optional parent absence remains distinct from present structs with null fields, empty collections, and collections containing null. The collection shape resolver handles physical LIST wrappers and MAP entries. Maps use the existing ordered SQL map carrier, retaining order and rejecting null or duplicate keys. A MAP without a declared value field yields an ordered immutable key list, including repeated keys. It preserves empty and absent collections. A MAP with a declared value field remains a map even when every value is null.

Input arrays are borrowed during reconstruction; output container structures are detached and immutable. Scalar values retain their decoded representation. Cancellation is checked before planning and during row/tree traversal. No reflection or runtime code generation is required.

Reference semantics: [nested encoding](https://parquet.apache.org/docs/file-format/nestedencoding/) and [logical LIST/MAP compatibility rules](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#nested-types), and the [key-only MAP interoperability fixture](https://github.com/apache/parquet-testing/blob/master/data/map_no_value.md).

Dependency history: physical leaf planning `9262978` (local cherry-pick `37a8837`) and row boundaries `d7a88bb` (local cherry-pick `ce03571`). Collection shape resolution `a38d2d6` is integrated as local cherry-pick `c181374`.
