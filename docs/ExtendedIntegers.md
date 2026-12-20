# Extended SQL integers

Use `UHUGEINT` (alias `UINT128`) for an unsigned 128-bit identifier or counter. Its range is 0 through 340282366920938463463374607431768211455. The CLR value is `System.UInt128`. Use `BIGNUM` for signed integers wider than a fixed-width column. Its CLR value is `System.Numerics.BigInteger`.

## Preserving exact input

Start with decimal text and cast it explicitly when a literal might exceed the ordinary parser's range. A floating-point input may have already lost information before the cast.

```sql
SELECT '340282366920938463463374607431768211455'::UINT128 AS counter,
       '-123456789012345678901234567890123456789012345'::BIGNUM AS balance;
SELECT TRY_CAST('-1' AS UHUGEINT) AS invalid_counter;
```

A failed `TRY_CAST` produces SQL null. Conversions to smaller integers check both boundaries. `BIGNUM` text accepts an optional sign and up to 100,000 decimal digits after trimming surrounding whitespace. The sign does not consume the digit budget. Leading zeros do. Decimal points and exponents are invalid in this integer text format. The same magnitude ceiling applies to arithmetic results.

## Arithmetic and grouping

Two `UHUGEINT` operands use checked unsigned arithmetic. Overflow and underflow raise `OverflowException`. Mixing an unsigned 128-bit value with a signed integer promotes integer arithmetic to `BIGNUM`. For a result that may exceed the unsigned range, explicitly cast one operand before adding.

```sql
SELECT '340282366920938463463374607431768211455'::BIGNUM + 1 AS next_counter;
SELECT '-17'::BIGNUM // 5 AS quotient, '-17'::BIGNUM % 5 AS remainder;
```

Integer division truncates toward zero. The second query returns −3 and −2. A zero integer divisor produces null for `//` and `%`. The `/` operator uses floating-point division. Mixing in binary floating-point values can lose precision. Decimal arithmetic remains subject to the decimal precision limit.

For integral input, `SUM` of extended integers accumulates an exact signed total. `AVG` returns a double. Equal integer keys across supported numeric representations share comparison and grouping semantics.

## Storage and compatibility

SQL tables store these values as invariant decimal text in the existing scalar cell format. The declared type restores the CLR representation during replay and checkpoint recovery. Readers must understand the new type declarations to reopen these tables. Test older application versions before using a new type in a shared database.

This support covers SQL scalar values. It does not add an arbitrary-precision column encoding to external formats, a configurable per-session digit budget, or specialized vector kernels for these types.
