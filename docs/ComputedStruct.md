# Computed struct projections

Use `CASE`, `IF` or `COALESCE` to choose a struct in a derived table. The outer query can then project `s.*` or `unnest(s)` from the computed column.

```sql
SELECT s.*
FROM (
    SELECT IF(i = 0, struct_pack(city := 'York'), struct_pack(code := 7)) AS s
    FROM range(2) t(i)
) q;
```

| city | code |
| --- | --- |
| York | NULL |
| NULL | 7 |

The planner matches field names without regard to case and keeps them in the order they first appear across branches. Missing fields and null structs produce nulls. Use `unnest(s, recursive := true)` for nested structs.

The inner projection evaluates the selected struct once per row. The outer query reads that result. Use this two-step form for conditional expressions. A selected scalar value cannot expand into struct fields and raises `FormatException`.
