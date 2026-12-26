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

For unkeyed members, `UNION` removes duplicate rows for that relation across its seed and recursive generations. Each relation tracks its own duplicates. `UNION ALL` preserves duplicates. Definitions can use `MATERIALIZED` or `NOT MATERIALIZED` and depend on ordinary helper definitions, including acyclic forward references.

Members can also declare `USING KEY` and can be mixed with unkeyed members in the same cycle. A keyed member retains one accumulated row per key, replacing the previous payload when that key is updated. With `UNION`, only changed keyed rows enter the next working generation. With `UNION ALL`, raw candidates enter the next working generation, including unchanged and duplicate rows. The result of a keyed member contains its final accumulated rows. `recurring.name` reads the named member's accumulated state as it stood before the current generation. Every step sees the same prior snapshot.

```sql
WITH RECURSIVE
  a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 3),
  b(id, v) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM a WHERE v < 3)
SELECT id, v FROM a;
-- (1, 3)
```

Each member reconciles its seed and step columns by position using the common types and collations of a set operation. A wider declaration can propagate through several members before any rows are read. Both operands convert to the resolved types before duplicate detection or keyed replacement. A value that overflows its common numeric type raises `OverflowException`.

Keyed results are materialized by default. In a pure cycle, `AS NOT MATERIALIZED` lets each scan run independently and return the final keyed rows. Use a reduction such as `USING KEY (id, MIN(v))` to retain the smallest value seen for each key.

If any member uses a volatile operation such as `nextval`, all members share one execution, including under `AS NOT MATERIALIZED`. Each scan replays its member's accepted rows and resumes the cycle only when it needs more. A streaming limit can stop partway through a generation. Reading a keyed result still requires convergence.

Use terminating steps for keyed results, materialized results and writes. When reading a streaming unkeyed member, an outer `LIMIT` can stop the recursion once enough rows arrive. Re-enumerating a query evaluates it again from its seeds. Cancelling one reader leaves other readers independent.
