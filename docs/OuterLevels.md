# Nested query references

Expressions in nested scalar and predicate subqueries can refer to columns in enclosing queries. Unqualified names resolve in the nearest enclosing scope containing that column. A local column shadows columns with the same name in outer scopes.

```sql
SELECT (SELECT (SELECT value)) FROM (VALUES (1), (2)) t(value);
```

Each outer row supplies its own captured values to the nested query.
