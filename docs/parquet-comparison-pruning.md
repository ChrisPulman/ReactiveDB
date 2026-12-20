# Parquet integer comparison pruning

`QueryParquetAsync` can skip row groups for a single flat signed INT32 or INT64 comparison against an integer literal using `=`, `!=`, `<>`, `<`, `<=`, `>`, or `>=`.

```sql
SELECT x FROM read_parquet('input') WHERE x >= 42
SELECT * FROM read_parquet('input') WHERE x <> 42
```

Pruning requires matching inline column metadata, a type-defined column order, and exact, well-formed modern minimum and maximum statistics. Missing, inexact, reversed, or malformed bounds retain the group. An inequality excludes a group only when both bounds equal the operand. Range comparisons preserve strict versus inclusive boundaries without incrementing or decrementing literals, including integer extrema.

The residual SQL predicate still evaluates every retained row. Null values never satisfy these comparisons; missing bounds in all-null groups retain scanning. Comparisons against `NULL`, compound predicates, annotated columns, and nested schemas use residual evaluation. Projection support remains `*` or one unqualified column name.

`ParquetPruningTests` compares optimized queries with parenthesized residual equivalents and checks bytes read. `ParquetPruningBenchmarks.ComparisonScan` and `ComparisonPrune` measure each additional operator with the same independently encoded two-group input.
