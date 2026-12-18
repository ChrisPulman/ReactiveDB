# Unpivot lists

`unpivot_list(expression, ...)` constructs a list in argument order, retaining null elements. Zero arguments produce an empty list. Elements use a common SQL type: integral values widen to BIGINT when required, and mixed numeric values widen to decimal or floating point. Nested lists use the same recursive conversion.

```sql
SELECT unpivot_list(1, 2.5, NULL); -- [1.0, 2.5, NULL]
```

Incompatible source types produce a `FormatException` identifying `UNPIVOT_LIST` and requesting an explicit `CAST`.

`PIVOT_WIDER` is supported as a spelling of the simplified `PIVOT` statement, including `ON`, `USING` and `GROUP BY` clauses.
