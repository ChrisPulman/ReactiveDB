# List lambdas

Use these expressions in a SQL query passed to `database.Current.QuerySql(sql, cancellationToken)`. Each lambda can read columns from the current row. A parameter with the same name as a column or an enclosing parameter takes precedence.

```sql
SELECT list_transform([10,20], lambda x, i: x + i) AS adjusted,
       list_filter([1,NULL,3], lambda x: x > 1) AS kept,
       list_reduce([1,2,3], lambda total, x: total + x, 10) AS total;
```

The results are `[11,22]`, `[3]` and `16`. The optional last lambda parameter gives the one-based position in the original list.

| Function | Aliases | Behavior |
| --- | --- | --- |
| `list_transform` | `list_apply`, `array_transform`, `array_apply` | Applies the expression to every element, including nulls. |
| `list_filter` | `array_filter` | Keeps elements where the predicate evaluates to true. |
| `list_reduce` | `array_reduce` | Combines the accumulator and the next element from left to right. |

Without a seed, reduction starts with the first element and calls the lambda at position two. Supply a seed to start at position one and allow empty lists. An explicit null seed counts as supplied. A null input list returns null for all three operations.

The arrow forms `x -> x + 1` and `(a,x) -> a + x` are also accepted.

## List comprehensions

Use `[expression FOR element IN items]` to transform a list. Add a second variable for the original one-based position and an optional `IF` predicate to filter elements before evaluating the expression.

```sql
SELECT [x * x FOR x IN [1,2,3]] AS squares,
       [i FOR x,i IN [4,5,6] IF x > 5] AS positions,
       [CAST(x AS INTEGER) FOR x IN ['skip','2'] IF x <> 'skip'] AS numbers;
```

The results are `[1,4,9]`, `[3]` and `[2]`. Only a true predicate keeps an element. False and null skip the projection, including any cast it contains. A null input list returns null and an empty input produces an empty list.

An inner comprehension can use outer variables and row columns. Its own parameters shadow those names. For example, `SELECT [[x + y FOR y IN [1,2]] FOR x IN [10,20]]` returns `[[11,12],[21,22]]`.
