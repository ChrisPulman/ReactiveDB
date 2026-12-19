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
`scan, filter, grouped aggregate`). DOUBLE sums retain the existing decimal accumulation
behavior, including overflow for nonfinite inputs. `SqlDoublePredicateBenchmarks` compares
the scalar reference and vector filter with ordinary and boundary-heavy data.
