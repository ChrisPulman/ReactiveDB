# Physical nested schema planning

`ParquetNestedPlan.Create(schema, cancellationToken)` internally plans the preorder rows returned by `Parquet.ReadSchemaAsync`. The root is excluded from paths and level counts. Leaves retain physical order, the original schema index, and their immediate root field ordinal. Path components are copied and exposed read-only; names containing dots retain their identity.

Each optional or repeated field contributes one definition level; each repeated field contributes one repetition level. `RepeatedAncestorDefinitionLevels` lists definition thresholds from root to leaf, including a repeated leaf itself. Structural groups, LIST/MAP annotations and legacy repeated fields use the same physical traversal without rewriting paths.

Validation rejects incomplete or trailing trees, inconsistent paths or depths, invalid repetition identifiers, duplicate sibling names and invalid group/leaf child counts with row-indexed format errors. Root-relative depth is limited to 64. Cancellation is checked before traversal and at every row. This stage does not decode data pages.

The level semantics follow the [nested encoding specification](https://parquet.apache.org/docs/file-format/nestedencoding/). `ParquetNestedPlanBenchmarks` materializes and consumes a plan from an inspected schema.

The list/map test inputs embed the unmodified Apache Parquet testing corpus files `nested_lists.snappy.parquet` and `nested_maps.snappy.parquet` from commit dd09f3582a7aa86ad6cc6d8445972c845b7b9698 ([source and Apache-2.0 license](https://github.com/apache/parquet-testing/tree/dd09f3582a7aa86ad6cc6d8445972c845b7b9698)). They are independently produced inputs; no fixture download is needed during tests.
