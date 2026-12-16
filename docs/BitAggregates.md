# Bitwise aggregates

`bit_and`, `bit_or` and `bit_xor` reduce integer values in grouped and windowed queries. Null inputs are ignored and an empty input returns null. The reductions support `DISTINCT` and `FILTER`.

`list_bit_and`, `list_bit_or` and `list_bit_xor` operate on list elements. The same operations can be selected using `list_aggregate`.

```sql
SELECT bit_or(value) FROM (VALUES (1), (2), (NULL)) t(value);
SELECT list_bit_xor([1, 2, 3]);
-- 3, 0
```
