# Enclosing values in grouped queries

Grouped subqueries can reference enclosing columns in projections and `HAVING` predicates. Expressions can combine those values with aggregate results. Local names resolve first, so a local column must be grouped or aggregated even when an outer column has the same name.

```sql
SELECT (SELECT SUM(j) + i FROM range(2) b(j)) FROM range(2) a(i);
```
