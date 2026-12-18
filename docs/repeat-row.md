# Repeated rows

`repeat_row(fields..., num_rows=count)` supplies a streaming FROM source. The required constant count is a nonnegative BIGINT. Zero produces an empty relation. Fields preserve their SQL value types and nulls; default names start at `column0`.

```sql
SELECT id, label
FROM repeat_row(7, 'sample', num_rows=3) AS r(id, label)
WHERE id > 0 ORDER BY id;
```

The `num_rows := count` spelling also works. Each field is evaluated once per enumeration, including volatile expressions, and the captured values are repeated. Fields cannot reference other source columns. Column aliases, joins, filters and ordering use the ordinary query pipeline. LIMIT can stop a large source early; cancellation interrupts enumeration. Negative, null, missing and overflowing counts are rejected.
