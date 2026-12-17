# CAST_TO_TYPE

`CAST_TO_TYPE(value, reference)` converts a value to the declared SQL type of
the reference. The reference value is never evaluated. Typed nulls and stored
columns retain their types even when their values are null.

```sql
SELECT cast_to_type('42', NULL::INTEGER);
SELECT cast_to_type(12.345, NULL::DECIMAL(8,2));
```

Null source values remain null. Invalid conversions and out of range values
raise a conversion error. An untyped null or an expression without declared
type metadata cannot supply a target. Exactly two arguments are required.
