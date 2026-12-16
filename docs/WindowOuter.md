# Outer references in window queries

Window queries inside correlated subqueries can use enclosing columns in projected expressions, window arguments, partition keys, ordering keys, aggregate filters and qualifying predicates. Unqualified names resolve to the nearest scope that contains them.

```sql
SELECT (SELECT SUM(i + j) OVER (PARTITION BY i ORDER BY i + j)
        FROM range(1) b(j)) AS value
FROM range(2) a(i);
```
