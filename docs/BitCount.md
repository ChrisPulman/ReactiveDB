# Integer bit counts

`bit_count(value)` returns the number of set bits in the fixed-width two's complement representation of an integer. Its result is a `TINYINT`. Null input returns null.

```sql
SELECT bit_count(5), bit_count(CAST(-1 AS SMALLINT));
-- 2, 16
```
