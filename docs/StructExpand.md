# Struct wildcard projections

Use `s.*` to return a struct's fields in declaration order when the query planner knows the field names. Apply `EXCLUDE`, `REPLACE` and `RENAME` from left to right.

```sql
SELECT s.* EXCLUDE (b) RENAME (a AS first)
FROM (SELECT struct_pack(a := 1, b := 2, c := 3) AS s) t;
```

This returns `first = 1` and `c = 3`. To change the value of a field, write `s.* REPLACE (s.a + 1 AS a)`. Replacement expressions use the input query scope. Excluding or renaming an unknown field raises an argument error.

You can also select individual fields by name. Use `t.s.a` to qualify the struct with the source alias, or `s.child.b` to read a nested field. Exact column bindings take precedence over field paths.

## Expanding a nested field

Use a path to select the part of the record to expand. The following query exposes two columns from `address` and leaves the other fields of `customer` out of the result.

```sql
SELECT customer.address.* EXCLUDE (postcode)
FROM (
    SELECT struct_pack(
        id := 1,
        address := struct_pack(city := 'York', country := 'UK', postcode := 'YO1')
    ) AS customer
) t;
```

Use `unnest(customer.address)` to return every immediate field of the address. Add `recursive := true` to expand deeper structs in that field. The planner needs a declared or inferred field list even when the input is empty.
