# Mathematics with extended integers

`UHUGEINT` is an unsigned 128-bit integer, represented by `UInt128`.
`BIGNUM` is a signed arbitrary-precision integer, represented by `BigInteger`
within the configured digit limit. Cast large values from text so they are not
rounded by a floating-point literal before the function receives them.

## Exact integer functions

`ABS`, `CEIL`/`CEILING`, `FLOOR`, `TRUNC`, `ROUND`,
`ROUND_EVEN`/`ROUNDBANKERS` and `EVEN` operate on these integer inputs
without a floating-point intermediate and preserve the input type. With a
nonnegative precision, rounding an integer leaves it unchanged. At negative
precision, `ROUND` rounds ties away from zero, `ROUND_EVEN` rounds ties to
even, and `TRUNC` removes the lower digits toward zero. `EVEN` moves an odd
integer away from zero to the next even integer.

```sql
SELECT round('-125'::BIGNUM, -1) AS away_from_zero,
       round_even('-125'::BIGNUM, -1) AS ties_to_even,
       trunc('-125'::BIGNUM, -1) AS truncated,
       even('-125'::BIGNUM) AS next_even;
-- -130, -120, -120, -126
```

`SIGN` inspects the exact value and returns a signed byte containing -1, 0 or
1. Extended integers are finite: `ISFINITE` is true, while `ISINF` and `ISNAN`
are false. `BIT_COUNT` returns a `short` for UHUGEINT and an `int` for
BIGNUM, counting the set bits of the absolute magnitude for negative BIGNUMs.

```sql
SELECT sign('-999999999999999999999999999999999999999'::BIGNUM),
       bit_count('-5'::BIGNUM), isfinite('0'::UHUGEINT);
-- -1, 2, true
```

`GCD` and `LCM` use exact nonnegative magnitudes. Two UHUGEINT operands
produce UHUGEINT, with checked overflow for LCM. If an operand is BIGNUM, or
UHUGEINT is mixed with another integral type, the result is BIGNUM.
`GCD(0,0)` and an LCM with a zero operand return zero. `BINOM`, `FACTORIAL`
and postfix `!` return BIGNUM when an input is an extended integer. Negative
binomial arguments and negative factorial inputs fail. `BINOM(n,k)` returns
zero when `k > n`.

```sql
SELECT gcd('12'::UHUGEINT, '18'::UHUGEINT),
       lcm('12'::BIGNUM, 18), binom('5'::BIGNUM, 2),
       factorial('5'::UHUGEINT);
-- 6, 36, 10, 120
```

Exact results are checked against their domain. For example, `EVEN` of the
maximum UHUGEINT overflows. Extended factorial accepts arguments through
25,205. BIGNUM conversions and results obey the [session digit
limit](BigNumberLimits.md), whose default is 100,000 decimal digits. Ordinary
integer overloads retain their own types and limits.

Integer `//` truncates toward zero and `%` gives a remainder with the dividend's
sign. An exact zero divisor returns SQL NULL in the current arithmetic profile.
The `/` operator returns a floating-point quotient. For two integer operands including a BIGNUM or UHUGEINT, the engine rounds the ratio to DOUBLE once. Two equally large nonzero integers therefore yield 1 even when each exceeds the DOUBLE range. See [extended
integers](ExtendedIntegers.md) for arithmetic promotion and storage.

## Floating-point functions

Roots, logarithms, powers, exponentials, trigonometric and hyperbolic
functions, `RADIANS`, `DEGREES`, `GAMMA` and `LGAMMA` convert extended
integers to DOUBLE and return DOUBLE. Conversion can round a large integer or
produce infinity, so these operations are approximate even for exact inputs.
`FDIV` and `FMOD` likewise use floating-point arithmetic on extended integers.
`FDIV` floors its quotient, while `FMOD` uses the divisor's sign for the
remainder. A FLOAT operand selects FLOAT unless the other operand is DOUBLE.

```sql
SELECT sqrt('144'::BIGNUM), power('2'::UHUGEINT, 3),
       fdiv('-7'::BIGNUM, 3), fmod('-7'::BIGNUM, 3);
-- 12.0, 8.0, -3.0, 2.0
```

The usual real-domain checks apply after conversion. For example,
`sqrt('-1'::BIGNUM)` and `ln('0'::BIGNUM)` raise
`ArgumentOutOfRangeException`. `GAMMA(0::BIGNUM)` returns positive infinity,
`GAMMA((-1)::BIGNUM)` returns NaN, and `LGAMMA((-1)::BIGNUM)` returns
positive infinity. Floating results can also overflow to infinity. SQL NULL
inputs propagate through these functions.

[IEEE floating-point values](IeeeFloatingPoint.md) describes FLOAT and DOUBLE
result declarations, signed zero, classification, `NEXTAFTER`, and the
distinction between fixed-point decimal and exponent-form floating literals.
