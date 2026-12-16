# Casts in VALUES rows

Use a cast to give a constant in a `VALUES` row an explicit type. The same forms work in a standalone query, a derived table, and a direct insert.

```sql
VALUES (CAST('42' AS INTEGER)), (TRY_CAST('bad' AS INTEGER)), ('7'::INTEGER);

SELECT amount
FROM (VALUES (CAST('12.50' AS DECIMAL(9, 2))), ('4.25'::DECIMAL(9, 2))) AS prices(amount);

CREATE TABLE readings (value INTEGER);
INSERT INTO readings VALUES (CAST('42' AS INTEGER)), (TRY_CAST('unknown' AS INTEGER));
```

`CAST` and `::` use strict conversion. An invalid value or an out-of-range integer raises `FormatException`. `TRY_CAST` returns null when conversion fails. All three preserve null. An unknown type or invalid precision fails during binding, including in `TRY_CAST`.

Each row must have the same number of fields. Standalone `VALUES` columns are named `col0`, `col1`, and so on. A derived table can rename them as shown above. These casts use constant values and do not refer to columns from another row or table. See [Queries](Queries.md) for supported conversions and type names.
