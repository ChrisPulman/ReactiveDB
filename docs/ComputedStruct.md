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

The inner projection evaluates the selected struct once per row. The outer query reads that result. A selected scalar value cannot expand into struct fields and raises `FormatException`.

## Direct expansion

Pass a conditional expression directly to `unnest` when you only need its fields.

```sql
SELECT i, unnest(IF(i = 0, struct_pack(city := 'York', code := 7), NULL))
FROM range(2) t(i);
```

The first row contains York and 7. The second row retains its input value of 1 with nulls in both fields. Sibling fields share one selected struct per input row. If a list expands alongside it, the list's output rows reuse that selection. Use `recursive := true` or `max_depth := 2` to expand nested structs. Conditional lists retain the usual list behavior, so a null or empty list produces no rows.
