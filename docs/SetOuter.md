# Correlated set operations

A subquery can reference enclosing columns in `SELECT` and `VALUES` operands. Each operand resolves its own local columns before searching enclosing scopes. Qualify an outer name with its table alias to distinguish it from a local column.

```sql
SELECT n
FROM (VALUES (1), (2), (3)) o(n)
WHERE n IN (
    VALUES (n + 1), (n), (0)
    EXCEPT SELECT 2
)
ORDER BY n;
```

The result contains 1 and 3. Each outer row supplies a new value of `n`. The constructor includes that value and its successor, then `EXCEPT` removes 2.

Use `UNION ALL` to preserve duplicate candidates. An enclosing scalar query must still return at most one row. For several matches, use `IN`, `EXISTS` or a lateral join.
