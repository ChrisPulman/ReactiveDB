# Extended SQL integers

Use `UHUGEINT` (alias `UINT128`) for an unsigned 128-bit identifier or counter. Its range is 0 through 340282366920938463463374607431768211455. The CLR value is `System.UInt128`. Use `BIGNUM` for signed integers wider than a fixed-width column. Its CLR value is `System.Numerics.BigInteger`.

## Preserving exact input

Start with decimal text and cast it explicitly when a literal might exceed the ordinary parser's range. A floating-point input may have already lost information before the cast.

```sql
SELECT '340282366920938463463374607431768211455'::UINT128 AS counter,
       '-123456789012345678901234567890123456789012345'::BIGNUM AS balance;
SELECT TRY_CAST('-1' AS UHUGEINT) AS invalid_counter;
```

A failed `TRY_CAST` produces SQL null. Conversions to smaller integers check both boundaries. `BIGNUM` text accepts an optional sign and up to the [session digit limit](BigNumberLimits.md) (100,000 by default) after trimming surrounding whitespace. The sign does not consume the digit budget. Leading zeros do. Decimal points and exponents are invalid in this integer text format. The same magnitude ceiling applies to arithmetic results.

## Arithmetic and grouping

Two `UHUGEINT` operands use checked unsigned arithmetic. Overflow and underflow raise `OverflowException`. Mixing an unsigned 128-bit value with a signed integer promotes integer arithmetic to `BIGNUM`. For a result that may exceed the unsigned range, explicitly cast one operand before adding.

```sql
SELECT '340282366920938463463374607431768211455'::BIGNUM + 1 AS next_counter;
SELECT '-17'::BIGNUM // 5 AS quotient, '-17'::BIGNUM % 5 AS remainder;
```

Integer division truncates toward zero. The second query returns −3 and −2. A zero integer divisor produces null for `//` and `%`. The `/` operator uses floating-point division. Mixing in binary floating-point values can lose precision. Decimal arithmetic remains subject to the decimal precision limit.

For integral input, `SUM` of extended integers accumulates an exact signed total. `AVG` returns a double. Equal integer keys across supported numeric representations share comparison and grouping semantics.

## Numeric functions

`ABS`, `CEIL`/`CEILING`, `FLOOR`, `EVEN`, `ROUND` and `TRUNC` operate on `UHUGEINT` and `BIGNUM` exactly and preserve the input's CLR integer type. `SIGN` reports the sign without converting the value to floating point. For extended integers, `ISFINITE` returns true, while `ISINF` and `ISNAN` return false. These functions propagate SQL nulls.

`BIT_COUNT` counts set bits in a `UHUGEINT` and returns a `short`. For `BIGNUM` it counts the bits in the absolute magnitude and returns an `int`, including for negative values.

`GCD` and `LCM` (also available as `GREATEST_COMMON_DIVISOR` and `LEAST_COMMON_MULTIPLE`) use exact integer arithmetic. A pair of `UHUGEINT` operands returns `UInt128`, with checked overflow. Other pairs containing an extended integer return a `BigInteger` subject to the digit ceiling.

`BINOM`, `FACTORIAL` and postfix `!` return `BigInteger` when given extended-integer input. The result must fit the session digit ceiling. Extended-integer factorial accepts nonnegative inputs through 25,205. Larger inputs exceed the supported factorial limit. These extended overloads do not change the result types and limits of ordinary integer inputs.

## Counter statistics and presentation

For a sequence of large integer counters, the variance and standard deviation aggregates use a wide integer observation as a reference point. This includes signed and unsigned 64-bit readings whose magnitude reaches 2⁵², where `DOUBLE` can no longer represent half-unit steps. They subtract that reference from subsequent integer readings before converting the difference to `DOUBLE`. This preserves small changes around a large baseline. The running mean and second moment use floating-point arithmetic. The result is still subject to floating-point range and rounding limits.

`GREATEST` and `LEAST` compare mixed extended and ordinary integers as exact values. Mixed fixed-point inputs use the decimal precision limit. `EQUI_WIDTH_BINS` interpolates wide integer bounds in the integer domain. `BAR` computes filled eighths exactly for extended integer bounds or values when all three data operands are integers and the requested character width is integral. Byte-size formatters truncate to one fractional digit and retain the largest supported suffix for larger counts.

## Factorial measurements

`SqlExtendedFactorialBenchmarks` checks the balanced multiplication tree against sequential multiplication before timing both implementations. Measurements used BenchmarkDotNet on Windows x64 with .NET 10, two warmup iterations and eight measured iterations of 100 ms each.

| Operand | Sequential time | Balanced time | Sequential allocation | Balanced allocation |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 5.06 µs | 3.24 µs | 8.08 KB | 3.31 KB |
| 2,048 | 900.65 µs | 197.99 µs | 2,320.44 KB | 85.58 KB |

## Storage and compatibility

SQL tables store these values as invariant decimal text in the existing scalar cell format. The declared type restores the CLR representation during replay and checkpoint recovery. Readers must understand the new type declarations to reopen these tables. Test older application versions before using a new type in a shared database.

This support covers SQL scalar values. It does not add an arbitrary-precision column encoding to external formats or specialized vector kernels for these types.
