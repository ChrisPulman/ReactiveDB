# Directional rounding and sign

`ceil(value)` and `ceiling(value)` return the least integer greater than or
equal to the input. `floor(value)` returns the greatest integer less than or
equal to the input. `ceiling` is an alias for `ceil`. FLOAT, DOUBLE and DECIMAL
inputs retain their type; integral inputs are promoted to DOUBLE.

`sign(value)` returns -1 for a negative value, 0 for zero, and 1 for a positive
value. Its result is a signed byte. NaN returns 0; positive and negative
infinity return 1 and -1 respectively.

`even(value)` rounds away from zero to the next even integer, leaving an
already even integer unchanged. Its result is DOUBLE. The rounding functions
retain infinities. All five functions accept one numeric argument, propagate
NULL, and reject nonnumeric inputs.

```sql
SELECT ceil(2.3), ceiling(-2.3), floor(-2.3);
-- 3, -2, -3

SELECT sign(-12), sign(0), sign(12);
-- -1, 0, 1

SELECT even(2.1), even(-2.1), even(2);
-- 4, -4, 2
```
