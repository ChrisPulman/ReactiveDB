# Parquet field identifiers

Use `ParquetField.Scalar("customer", typeof(int)).WithFieldId(42)` to write the optional signed 32-bit schema identifier. Struct, list, map and child fields accept the same method. Synthetic repeated wrappers have no identifier. Copies made by `AsRequired` preserve identifiers. Existing schema metadata queries expose these identifiers through `field_id`. SQL projections continue to bind by field names.

## Reading by identifier

Pass a readable, seekable stream, a map from output aliases to integer IDs and
a cancellation token to `Parquet.ReadByFieldIdAsync`. For example, the entry
`["account"] = 42` returns the field as `account` even if a producer renamed
`customer` in a newer file. The call snapshots the map. Keep the stream open
while enumerating the rows and dispose it yourself afterwards.

The reader resolves requested IDs against one footer and returns each selected
value under its exact output alias. Multiple aliases may select the same ID.
Selecting a struct retains its descendants; selecting a child returns that
child under its alias. An empty selection yields an empty dictionary per row.

### Repeated fields

Selecting a list or map itself returns the whole collection: a list is an
`ImmutableArray<object?>` and a map exposes an ordered `IReadOnlyList<KeyValuePair<object, object?>>`. Selecting a scalar or
struct descendant through a repeated field instead returns an
`ImmutableArray<object?>` for each repetition. Arrays preserve element order,
nulls, empty sequences and every repeated level; they are not flattened.

For example, suppose `orders` is a list of structs with field ID 10, and its
`price` child has ID 11. For a row whose `orders` value is
`[{price: 12}, null, {price: 20}]`, the alias-to-ID selection
`{"all_orders": 10, "prices": 11}` produces these values:

| Output alias | Value |
| --- | --- |
| `all_orders` | `[{price: 12}, null, {price: 20}]` (whole list) |
| `prices` | `[12, null, 20]` (array of projected values) |

The same selection gives `null` for both aliases when `orders` is null, and
an empty array for both when it is empty. A null parent struct likewise gives
a null child value. For a list of lists, projecting an inner scalar from
`[[1, null], [], [2]]` gives `[[1, null], [], [2]]`: the outer and inner
arrays remain separate, including the empty inner array.

For a map with field ID 20, key ID 21 and scalar value ID 22, suppose the
entries in order are `("a", 4)` and `("b", null)`. The selection
`{"whole": 20, "keys": 21, "values": 22}` returns `whole` as an ordered `IReadOnlyList<KeyValuePair<object, object?>>`,
`keys` as `["a", "b"]`, and `values` as `[4, null]`. Key and value
descendants are separate arrays in entry order. Selecting the whole
collection alongside a descendant preserves both shapes.

### Pruning and errors

The reader skips unrelated column chunks. A descendant projection reads only
the physical leaves needed for that selection, so selecting map keys alone
does not read values and selecting values alone does not read keys. Selecting
the whole collection also requires its descendants. Nested field names are
case-sensitive during extraction. An absent or ambiguous identifier fails the
read, and cancellation is honored during enumeration.

### Measuring the cost of projection

Run `dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*ParquetRepeatedProjectionBenchmarks*'` to compare a full read with a field-ID read. Each row contains eight samples. Each sample has an integer and a 4,096-character payload. Both queries sum the integers, and setup checks both sums against the expected result.

A short Windows x64 .NET 10 run on 20 December 2026 measured these means with two warmups and four measured iterations per case. The unused text dominates the full read. Files with small or compressed sibling columns will have a different cost profile.

| Rows | Full read | Field-ID read | Full allocation | Field-ID allocation |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 16.94 ms | 1.49 ms | 25,525 KB | 870 KB |
| 4,096 | 516.62 ms | 24.24 ms | 816,074 KB | 27,127 KB |
