# Expressions in VALUES rows

Use constant expressions in `VALUES` fields in a standalone query, a derived table, or a direct insert. Arithmetic follows its usual precedence and parentheses can change the grouping.

```sql
VALUES (1 + 2 * 3, (1 + 2) * 3), (10 - 3, 18 / 2)
-- Both rows contain 7 and 9

SELECT label, amount
FROM (VALUES (upper('east'), 2 + 3), (lower('WEST'), 4 * 2)) AS items(label, amount)
```

Scalar functions and both searched and simple `CASE` expressions can combine constants.

```sql
VALUES (upper('hello'), length(lower('ABC')), coalesce(NULL, 2 + 3))
-- HELLO, 3, 5

VALUES (CASE WHEN 1 + 1 = 2 THEN 3 + 4 ELSE 0 END,
        CASE 2 WHEN 1 THEN 'one' WHEN 2 THEN 'two' ELSE 'other' END)
-- 7, two

CREATE TABLE readings (value INTEGER, label VARCHAR)
INSERT INTO readings VALUES (1 + 2, upper('ready')), ((2 + 2) * 3, 'next')
```

Each row must have the same number of fields. Standalone `VALUES` columns are named `col0`, `col1`, and so on. A derived table can rename them as above. Expressions in these rows cannot refer to columns from another row or table. Direct inserts also support destination defaults and sequence values as described in [Queries](Queries.md). See [Casts in VALUES rows](ValuesCasts.md) for explicit conversions.
