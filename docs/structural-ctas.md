# Structural CTAS inference (R15)

CREATE TABLE AS SELECT infers structure fields recursively, including lists and nested structures. Field values participate in the same scalar widening and list dimension checks as top-level columns. Null fields default to INTEGER when no non-null value establishes their type. Incompatible field sets fail instead of discarding fields.

Example: CREATE TABLE materialized AS SELECT struct_pack(a := [1,2]) AS v.

Grouped `list` and `array_agg` calls take `T[]`, and `min`, `max`, `first`, `last`, `any_value`, `arbitrary` and `mode` take `T`, from a typed argument before any group is read. `string_agg`, `group_concat` and `listagg` always store VARCHAR, `bool_and` and `bool_or` always store BOOLEAN, and `countif` and `count_if` always store BIGINT. Empty and all-null inputs therefore keep the element type, including inside structures and derived tables. For example, `CREATE TABLE names AS SELECT list(s) AS v FROM src WHERE false` stores `v` as VARCHAR[] when `s` is VARCHAR, and `max(s)` stores VARCHAR. The global aggregate still produces one null row. Journal replay and checkpoint recovery preserve the declaration. Untyped arguments, window aggregates other than a direct `countif` or `count_if` call, and other aggregates still use value inference.
