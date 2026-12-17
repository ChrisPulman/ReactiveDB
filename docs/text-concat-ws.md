# CONCAT_WS

`concat_ws(separator, value, ...)` joins one or more scalar values with the separator. Null values are omitted; empty strings remain values and therefore still receive separators. A null separator produces null, and all-null values produce an empty string. Scalar values use invariant SQL text notation.

```sql
SELECT concat_ws(', ', 'alpha', NULL, 42); -- alpha, 42
```
