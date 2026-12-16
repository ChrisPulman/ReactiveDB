# Mutually recursive common table expressions

`WITH RECURSIVE` can define a cycle of two or more named relations. Each relation in the cycle supplies a seed and a recursive step joined by `UNION` or `UNION ALL`. Every step must refer to at least one relation in the cycle. Seed and step outputs must match the declared column count.

All members advance synchronously. A step reads the previous generation of the relations it references. Recursion stops when every member produces an empty generation. A member that is temporarily empty can receive new rows from another member in a later generation.

```sql
WITH RECURSIVE
  a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 3),
  b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 3)
SELECT n FROM a ORDER BY n;
-- 0, 1, 2, 3
```

`UNION` removes duplicate rows for that relation across its seed and recursive generations. Each relation tracks its own duplicates. `UNION ALL` preserves duplicates. Definitions can use `MATERIALIZED` or `NOT MATERIALIZED` and depend on ordinary helper definitions, including acyclic forward references. `USING KEY` is not supported inside a recursive cycle.

Use terminating steps for materialized results and writes. For a streaming query, an outer `LIMIT` can stop the recursion once enough rows arrive. Re-enumerating a query evaluates it again from its seeds. Cancelling one reader leaves other readers independent.
