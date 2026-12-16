# Ordering an aggregate by an enclosing value

A subquery can order the inputs of an aggregate using a column from an enclosing row. For each target, the following query selects the closest candidate. The second key chooses the smaller candidate when two distances are equal.

```sql
SELECT target,
       (SELECT first(candidate ORDER BY abs(candidate - target), candidate)
        FROM (VALUES (1), (5), (9)) c(candidate)) AS nearest
FROM (VALUES (3), (8)) t(target)
ORDER BY target;
```

| target | nearest |
| --- | --- |
| 3 | 1 |
| 8 | 9 |

An unqualified name resolves in the nearest scope that defines it. Use `t.target` when an inner input has its own `target` column. Local ordering also works with text aggregation, weighted averages and tie breaking in `arg_min` and `arg_max`. With `DISTINCT`, each order key must still match an aggregate argument.
