# Outer names in join predicates

A subquery can use an enclosing column in its `JOIN ... ON` predicate. Local columns take precedence. Qualify an outer column with the source alias if the join also defines that column.

```sql
SELECT cutoff,
       (SELECT COUNT(*) FROM range(1) l(a)
        LEFT JOIN range(3) r(b) ON b < cutoff) AS n
FROM range(3) t(cutoff)
ORDER BY cutoff;
```

| cutoff | n |
| --- | --- |
| 0 | 1 |
| 1 | 1 |
| 2 | 2 |

The predicate runs before the left join adds a row for an unmatched input. At cutoff zero no right row qualifies. The preserved left row still counts toward `COUNT(*)`.

An `ASOF JOIN` can use an enclosing value to shift a lookup. For example, `ON a + cutoff >= b` matches the largest `b` at or below the shifted left value. Each operand of the comparison still needs a column from its own side of the join.

Missing names raise an argument error during binding. Each query subscription binds its own enclosing values.
