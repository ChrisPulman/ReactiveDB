# Parquet field identifiers

Use `ParquetField.Scalar("customer", typeof(int)).WithFieldId(42)` to write the optional signed 32-bit schema identifier. Struct, list, map and child fields accept the same method. Synthetic repeated wrappers have no identifier. Copies made by `AsRequired` preserve identifiers. Existing schema metadata queries expose these identifiers through `field_id`. SQL projections continue to bind by field names.

## Reading by identifier

Pass a readable, seekable stream, a map from output aliases to integer IDs and
a cancellation token to `Parquet.ReadByFieldIdAsync`. For example, the entry
`["account"] = 42` returns the field as `account` even if a producer renamed
`customer` in a newer file. The call snapshots the map. Keep the stream open
while enumerating the rows and dispose it yourself afterwards.

The reader resolves requested IDs against one footer and skips unrelated
column chunks. Selecting a struct retains its descendants. Selecting a
single child reads only its physical leaves and reconstructs its parent
path. An empty selection yields an empty dictionary per row.

A null parent struct produces a null child value. Nested field names are
case-sensitive during extraction. An absent or ambiguous identifier fails
the read. Paths through repeated values and collection elements are unsupported.
