# Numeric precision

`ROUND(value[, precision])` rounds midpoints away from zero. `TRUNC(value[, precision])` removes digits toward zero. Both default to zero decimal places. `ROUND_EVEN(value, precision)` and its alias `ROUND_BANKERS(value, precision)` round ties to the nearest even digit.

Positive precision counts fractional decimal places. Negative precision selects tens, hundreds and higher places.

```sql
SELECT ROUND(125, -1), ROUND_EVEN(125, -1), TRUNC(-129, -1);
-- 130, 120, -120

SELECT ROUND(2.675, 2), ROUND(CAST(2.675 AS DOUBLE), 2);
-- 2.68, 2.67
```

Signed integers and decimals retain their numeric type. Rounding unsigned integers through 32 bits produces a signed 64-bit result. Rounding unsigned 64-bit integers produces a signed 128-bit result. Truncation retains the original width. Rounding outside the input type's range raises an overflow error. Precision accepts signed 8-, 16-, 32- and 64-bit integers and unsigned 8- and 16-bit integers within the signed 32-bit range. Fractional and text precision operands are rejected.

Binary floating inputs retain their type. A binary value may fall just below or above the decimal midpoint even when multiplying by a power of ten appears to give an exact tie. The second example shows how this affects rounding.

A null value or null precision produces null. Nonfinite floating values are preserved. When the scale factor overflows a double, negative precision rounds finite inputs to zero and floating-point truncation returns the original input. Very large positive precision leaves existing digits unchanged.
