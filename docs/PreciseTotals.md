# Compensated totals

fsum and sumkahan sum numeric inputs with Kahan compensation. favg divides the compensated total by the accepted non-null count. Results are doubles.

`geometric_mean` and `geomean` average natural logarithms with compensation and exponentiate the result. Inputs must be positive.

To control the order of floating-point operations, use an aggregate-local ordering such as `fsum(value ORDER BY sequence_id)`. This also works for `product`. Explicit ordering buffers the accepted values and their sort keys.

These functions work with grouping, window frames and list reductions such as `list_fsum`, `list_favg` and `list_geometric_mean`. Null inputs are ignored. Empty or all-null aggregates return null. Finite precision means that input order can affect the result. A floating-point overflow can produce infinity.

```sql
SELECT fsum(v), favg(v), geometric_mean(v)
FROM (VALUES (1), (NULL), (4)) t(v);
-- 5.0, 2.5, 2.0
```
