# Grouping by projection aliases

Use a projected alias in `GROUP BY` to name a grouping expression once. The following queries group the same input by parity and produce the same counts.

```sql
SELECT i % 2 AS parity, COUNT(*) AS total
FROM range(5) t(i)
GROUP BY parity

SELECT i % 2 AS parity, COUNT(*) AS total
FROM range(5) t(i)
GROUP BY i % 2
```

An input column name takes precedence over a projection alias with the same name. Choose a distinct alias when the grouping expression should be used. For example, in the query below `GROUP BY i` groups by the source column `i`, even though the projection also names an expression `i`.

```sql
SELECT i % 2 AS i, COUNT(*) AS total
FROM range(5) t(i)
GROUP BY i
```

An ordinal position can also identify a projection. Positions start at one, so `GROUP BY 1` groups by the first selected expression.

```sql
SELECT i % 2 AS parity, COUNT(*) AS total
FROM range(5) t(i)
GROUP BY 1
```

An ambiguous alias or an unknown grouping name is invalid. An ordinal must refer to a valid grouping expression in the projection. Zero, out of range positions, and aggregate expressions are invalid grouping keys.
