# Integer functions

`gcd(a, b)` and `greatest_common_divisor(a, b)` return the nonnegative greatest
common divisor. `lcm(a, b)` and `least_common_multiple(a, b)` return the
nonnegative least common multiple. Both functions return zero for two zeros.

Results use signed 64-bit integers, or signed 128-bit integers when either
operand is an `Int128`. Fractional operands raise `FormatException`.
Overflow raises `OverflowException`. Null operands produce null.

`factorial(n)` and postfix `n!` accept integers from 0 through 33.
The result uses the signed 128-bit SQL type `HUGEINT`, also spelled `INT128`.
Both zero and one have factorial one. Negative inputs and inputs above 33
raise `OverflowException`.

```sql
SELECT gcd(-12, 18), lcm(-4, 6), 5!, factorial(0);
-- 6, 12, 120, 1

CREATE TABLE products AS SELECT 33! AS result;
SELECT result, TRY_CAST(result AS BIGINT) AS narrowed FROM products;
-- 8683317618811886495518194401280000000, NULL
```

Use a quoted decimal string and an explicit cast for constants outside
the ordinary integer literal range. Stored `HUGEINT` values retain their
full precision through journal replay and checkpoints. Other numeric
operations may require explicit casts to supported input types.
