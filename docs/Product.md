# Product

`product(value)` multiplies the non-null values in each group and returns a double. An empty or all-null input returns null. A group containing zero returns zero when the other factors are finite and multiplication does not first overflow.

```sql
SELECT product(v), product(DISTINCT v) FROM (VALUES (2), (2), (3), (NULL)) t(v);
-- 12.0, 6.0
```

The aggregate supports `DISTINCT`, `FILTER`, grouping, and window frames. `list_product(list)` and `list_aggregate(list, 'product')` use the same rules for list elements. A null list returns null.

Multiplication uses double-precision floating point. Very small products can underflow to zero, large products can overflow, and changing the input order can change rounding.
