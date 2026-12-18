# Struct remapping

`remap_struct(source,target,mapping,defaults)` takes its output schema from the declared target type. Mapping fields name target fields and contain source field names. Missing fields use compatible defaults; existing nulls remain null. Nested records accept `ROW(source_name, inner_mapping)`. List children use the `list` mapping key. Invalid target names, missing values and incompatible casts raise errors.

The current declared type system supports named structs and their list/array children. Map target declarations are not available. Mapping and default expressions are evaluated with the source row.
