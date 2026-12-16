# Struct fields across subqueries

Within a subquery, a path can refer to a local struct column or to a struct in an enclosing query. Use a table alias to distinguish two columns with the same name.

```sql
SELECT (SELECT s.a + t.s.child.b
        FROM (SELECT struct_pack(a := 3) AS s) q) AS total
FROM (SELECT struct_pack(child := struct_pack(b := 4)) AS s) t;
```

The result is 7. The inner query reads `s.a` from its own row. The path `t.s.child.b` reads a nested field on the enclosing row. A nearer struct hides the entire outer column of the same name. If the local struct lacks the requested field, the query reports an unknown field.
