# Vectorized DOUBLE predicates

Table aggregates can evaluate DOUBLE column comparisons in batches. Supported predicates
compare a column with an integer, fixed-point, or exponent literal using `=`, `<>`, `!=`,
`<`, `<=`, `>`, or `>=`, with the literal on either side. `BETWEEN`, `AND`, `OR`, and
parentheses compose these predicates with INTEGER and BIGINT predicates.

```sql
SELECT COUNT(*) FROM measurements WHERE reading BETWEEN -1.5 AND 2e2;
SELECT bucket, COUNT(*) FROM measurements
WHERE reading > 0.5 OR reading = CAST('NaN' AS DOUBLE)
GROUP BY bucket;
```

The filter preserves SQL numeric comparison: finite doubles use decimal normalization,
signed zeros compare equal, NaN equals NaN and sorts above infinity, and null values never
match a comparison. Explicit string casts to DOUBLE support NaN and infinity constants.
Values close to a comparison boundary receive the scalar numeric comparison so neighboring
binary values that normalize to the same decimal remain equal. Other values use vector
comparison masks. Unsupported expression shapes retain the row engine.
Fixed-point literals requiring the extended decimal representation also retain the row engine.

`EXPLAIN` identifies eligible queries with `vectorized = scan, filter, aggregate` (or
`scan, filter, grouped aggregate`). Direct column projections can also use `scan, filter, projection`. DOUBLE sums retain the existing decimal accumulation
behavior, including overflow for nonfinite inputs. `SqlDoublePredicateBenchmarks` compares
the scalar reference and vector filter with ordinary and boundary-heavy data.

## Local comparison measurements

BenchmarkDotNet 0.15.8 ran in-process on a shared Windows x64 Core i7-12650H machine
with five warmups and fifteen 150 ms measurement iterations. The table shows mean
microseconds per filter operation and BenchmarkDotNet's reported error. Each row
compares the same data and SQL predicate in one run. The boundary input consists
of values at and just above 1, where SQL decimal comparison may require a second pass.

| Runtime | Rows | Input | Scalar (µs) | Vector (µs) |
|---|---:|---|---:|---:|
| .NET 10 | 2,048 | Ordinary | 53.08 ± 1.03 | 23.56 ± 1.88 |
| .NET 10 | 2,048 | Boundary | 37.99 ± 1.18 | 39.11 ± 0.58 |
| .NET 10 | 65,536 | Ordinary | 1,580.86 ± 19.70 | 665.90 ± 31.20 |
| .NET 10 | 65,536 | Boundary | 1,144.87 ± 39.83 | 1,234.73 ± 24.23 |
| .NET 11 | 2,048 | Ordinary | 38.85 ± 3.27 | 22.11 ± 0.84 |
| .NET 11 | 2,048 | Boundary | 41.00 ± 1.08 | 42.42 ± 0.92 |
| .NET 11 | 65,536 | Ordinary | 1,111.98 ± 25.26 | 689.08 ± 35.72 |
| .NET 11 | 65,536 | Boundary | 1,280.78 ± 24.08 | 1,354.48 ± 25.14 |

Ordinary inputs benefited at both sizes. Boundary results overlap at 2,048 rows,
and scalar execution was faster at 65,536 rows. Sampling chunk endpoints to switch
paths gave inconsistent results, so this implementation keeps the full comparison
and correction path. These JIT measurements apply only to the filter kernel.
