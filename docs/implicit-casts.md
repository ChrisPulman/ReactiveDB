# Implicit conversion inspection

`can_cast_implicitly(source_value, target_value)` returns a Boolean describing whether the source SQL type can implicitly convert to the target SQL type.

```sql
SELECT can_cast_implicitly(1::INTEGER, NULL::BIGINT); -- true
SELECT can_cast_implicitly(NULL::BIGINT, 1::INTEGER); -- false
SELECT can_cast_implicitly(NULL, 1::INTEGER);        -- true
```

The answer uses bound declarations, including typed nulls. Neither operand is evaluated. Literals use their ordinary SQL type; text contents do not determine convertibility. Integer widening, integer-to-decimal or floating promotion, decimal-to-floating promotion, REAL-to-DOUBLE, DATE-to-TIMESTAMP, and recursively compatible list, fixed-array, and named struct types are supported. Decimal precision and scale do not restrict the type-level answer.

The function requires exactly two arguments with known declarations. Cast an expression explicitly if it does not carry SQL type metadata. For example, `can_cast_implicitly(CAST(abs(1) AS INTEGER), NULL::BIGINT)` supplies the required type.
