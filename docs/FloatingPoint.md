# Floating-point functions

`nextafter(value, target)` returns the adjacent representable floating-point
value in the direction of `target`. If the operands compare equal, it returns
`target`, preserving the sign of zero. If either operand is NaN, the result is
NaN. A pair of `FLOAT` operands produces a `FLOAT`; other numeric pairs produce
a `DOUBLE`. A null operand produces null.

`signbit(value)` returns whether the sign bit of a numeric value is set. For
floating-point inputs this distinguishes negative zero from positive zero and
also reports the sign bit of infinities and NaNs. Decimal inputs are converted
to double for this operation. A null input produces null.

```sql
SELECT nextafter(CAST(1 AS FLOAT), CAST(2 AS FLOAT)) AS next_float,
       signbit(-1) AS negative,
       signbit(1) AS positive;
-- next_float is the FLOAT immediately above 1; negative is true; positive is false
```
