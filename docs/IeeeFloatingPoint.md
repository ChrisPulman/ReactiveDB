# IEEE floating-point values

SQL FLOAT and REAL use single-precision `float`, and DOUBLE uses `double`.
Unary minus preserves that width and flips the IEEE sign bit, including for
zero and NaN. `SIGNBIT` distinguishes negative zero from positive zero.
The input `0.0` is a fixed-point decimal literal,
while exponent notation such as `0e0` is DOUBLE.

```sql
SELECT typeof(0.0) AS fixed_type, typeof(0e0) AS floating_type,
       signbit(-0e0) AS negative_zero,
       signbit(-(-0e0)) AS positive_zero;
-- fixed_type is DECIMAL, floating_type is DOUBLE, true, false
```

For FLOAT inputs, unary negation, `ABS`, `EVEN`, `ROUND`, `ROUND_EVEN` /
`ROUNDBANKERS` and `TRUNC` retain single precision. The rounding functions
retain DOUBLE for DOUBLE inputs. `ROUND` uses ties away from zero, while
`ROUND_EVEN` uses ties to even. `TRUNC` moves toward zero. FLOAT and DOUBLE
operations are applied to the represented binary value, so decimal literals
such as 2.675 need not be exactly representable after conversion.

For a cast to `DECIMAL(p,s)`, see the [fixed-point conversion rule](WideMath.md).
Casting a finite `DOUBLE` to `VARCHAR` and back preserves its bits, including
the sign of zero. In particular, 2<sup>−25</sup> prints as
`2.9802322387695312E-08` and 2<sup>−958</sup> as `4.1045368012983762E-289`.

At sufficiently extreme negative decimal positions, rounding or truncating a
finite FLOAT or DOUBLE yields zero with the input sign. Extremely positive
positions leave finite values unchanged. Infinities and NaNs remain nonfinite.

```sql
SELECT signbit(round(-1e0, -400)) AS rounded_negative_zero,
       signbit(trunc(-1e0, -400)) AS truncated_negative_zero,
       typeof(round(CAST(2.5 AS FLOAT), 0)) AS single_result;
-- true, true, FLOAT
```

`SIGNBIT`, `ISFINITE`, `ISINF` and `ISNAN` declare BOOLEAN results, including
when the input relation is empty or all values are null. Null inputs produce
null. `SIGNBIT` reports the sign of negative zero and signed NaNs, while
`SIGN` reports the numerical sign.

`NEXTAFTER(x, y)` moves one representable value from `x` toward `y`. When
both operands are FLOAT/REAL, the result is single precision. Other known
numeric pairs produce DOUBLE. When declarations are known, this type is
available for empty result schemas as well. Unknown operand types need a
`CAST` in `CREATE TABLE AS`. Equal operands return the target, including its zero
sign. Moving from zero toward a positive value yields the smallest positive
subnormal of the selected precision. NaN propagates, and a null operand
returns null.

```sql
SELECT signbit(nextafter(0e0, -0e0)) AS target_is_negative_zero,
       isfinite(nextafter(0e0, 1e0)) AS next_is_finite;
-- true, true
```
