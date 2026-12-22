# Parquet integer comparison pruning

`QueryParquetAsync` can skip row groups for a single flat signed INT32 or INT64 comparison against an integer literal using `=`, `!=`, `<>`, `<`, `<=`, `>`, or `>=`.

```sql
SELECT x FROM read_parquet('input') WHERE x >= 42
SELECT * FROM read_parquet('input') WHERE x <> 42
```

Pruning requires matching inline column metadata, a type-defined column order, and exact, well-formed modern minimum and maximum statistics. Missing, inexact, reversed, or malformed bounds retain the group. An inequality excludes a group only when both bounds equal the operand. Range comparisons preserve strict versus inclusive boundaries without incrementing or decrementing literals, including integer extrema.

The residual SQL predicate still evaluates every retained row. Null values never satisfy ordinary comparisons. Missing bounds in all-null groups retain scanning. See [row-group pruning](ParquetPruning.md) for compound predicates, diagnostic callbacks and the full-scan control. Simple projections include a star, direct column lists and COUNT(*). A single unqualified ordering column can follow the predicate.

`ParquetPruningTests` compares identical SQL with pruning enabled and disabled and checks bytes read. `ParquetPruningBenchmarks.ComparisonScan` and `ComparisonPrune` use the same eight groups of 1,024 signed readings produced by the managed writer.
