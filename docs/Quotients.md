# Quotients and remainders

`DIVIDE(a,b)` aliases `a // b`. Integer operands truncate toward zero. Matching integer types retain their width, including unsigned 64-bit inputs. Floating and decimal division produce floating-point results.

`MOD(a,b)` aliases `a % b`. Its remainder takes the dividend's sign. Exact operands with a zero divisor return null for both integer division and modulo.

`FDIV(a,b)` returns a double quotient rounded down. `FMOD(a,b)` returns a floating-point remainder with the divisor's sign. It computes the remainder before adjusting its sign to avoid loss of precision for large quotients.

All four functions propagate null and require two numeric arguments.

```sql
SELECT DIVIDE(-7,2), FDIV(-7,2), MOD(-7,2), FMOD(-7,2);
-- -3, -4.0, -1, 1.0
```

`decimal_division(a, b[, scale])` divides exact decimal or integral operands and
returns `DECIMAL(38, scale)` (default scale: six). The constant scale must be in
0–38. Ties round to even; division by zero and precision overflow are errors.
Ordinary `/` still returns a floating-point quotient.
