# Struct wildcard projections

Use `s.*` to return a struct's fields in declaration order when the query planner knows the field names. Apply `EXCLUDE`, `REPLACE` and `RENAME` from left to right.

```sql
SELECT s.* EXCLUDE (b) RENAME (a AS first)
FROM (SELECT struct_pack(a := 1, b := 2, c := 3) AS s) t;
```

This returns `first = 1` and `c = 3`. To change the value of a field, write `s.* REPLACE (s.a + 1 AS a)`. Replacement expressions use the input query scope. Excluding or renaming an unknown field raises an argument error.

You can also select individual fields by name. Use `t.s.a` to qualify the struct with the source alias, or `s.child.b` to read a nested field. Exact column bindings take precedence over field paths.
