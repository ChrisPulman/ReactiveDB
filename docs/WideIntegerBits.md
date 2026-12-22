# Wide integer bit operations

`UHUGEINT` (also named `UINT128`) and `BIGNUM` work with integer bitwise operations. `&`, `|`, `xor(a, b)` and `~` operate on their exact integer values. Null operands propagate null. `UHUGEINT` is represented by `UInt128` and `BIGNUM` by `BigInteger`.

For binary AND, OR and XOR, combining a `UInt128` with another unsigned integer produces `UInt128`. Combining a `UInt128` with a signed integer, or using a `BIGNUM` operand, produces `BigInteger`. `BIGNUM` uses signed two's-complement bit semantics. Its results remain subject to the 100,000 decimal digit magnitude limit.

```sql
SELECT '340282366920938463463374607431768211455'::UINT128 & 3::UINT128 AS low_bits,
       xor('18446744073709551616'::BIGNUM, 3) AS toggled,
       ~'0'::BIGNUM AS complement;
-- 3, 18446744073709551619, -1
```

## Shifts

When either operand is an extended integer, a shift retains the type of its left operand. A left shift rejects a negative value or count with an overflow error. A nonzero value that cannot fit in the result type or exceeds the supported `BIGNUM` magnitude also raises an overflow error. Zero shifted left by any nonnegative count remains zero.

A right shift with a negative count returns zero. An oversized right shift of a fixed-width integer returns zero. `BIGNUM` right shifts sign-extend negative values. Packed `BIT` shifts reject negative counts.

```sql
SELECT '18446744073709551616'::UINT128 >> 64 AS high_word,
       '-8'::BIGNUM >> 2 AS signed_shift,
       '1'::BIGNUM << 100 AS wide_shift;
-- 1, -2, 1267650600228229401496703205376
```

## Reductions

`BIT_AND`, `BIT_OR` and `BIT_XOR` accept extended integers in grouped and windowed queries. The list forms `LIST_BIT_AND`, `LIST_BIT_OR` and `LIST_BIT_XOR` reduce list elements, and `LIST_AGGREGATE` can select the same operations by name. Reductions ignore null inputs and return null when there are no non-null values. Grouped aggregates support `DISTINCT` and `FILTER`.

```sql
SELECT bit_or(v) AS combined
FROM (VALUES ('18446744073709551616'::BIGNUM), ('3'::BIGNUM)) t(v);
-- 18446744073709551619

SELECT list_bit_xor(['18446744073709551616'::BIGNUM, '3'::BIGNUM]);
-- 18446744073709551619

SELECT v, bit_or(v) OVER (ORDER BY v ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS running_bits
FROM (VALUES ('1'::BIGNUM), ('2'::BIGNUM)) t(v)
ORDER BY v;
-- (1, 1), (2, 3)
```

## Bit position aggregation

`BITSTRING_AGG` treats extended integer inputs as absolute positions. With no bounds the packed result spans the smallest through largest observed position. With explicit inclusive bounds it spans those bounds. Each observed position sets one bit and gaps are zero. Positions and bounds are compared exactly, even when their absolute values exceed fixed-width integer ranges. The span must still fit a representable packed bit string.

```sql
SELECT bitstring_agg(v)
FROM (VALUES ('18446744073709551616'::BIGNUM),
             ('18446744073709551618'::BIGNUM)) t(v);
-- 101

SELECT list_bitstring_agg(['18446744073709551616'::BIGNUM,
                           '18446744073709551618'::BIGNUM],
                          '18446744073709551615'::BIGNUM,
                          '18446744073709551619'::BIGNUM);
-- 01010
```

Null observations are ignored and an empty input returns null. Duplicate positions set the same bit. Explicit bounds must be constant, non-null, ordered and large enough to contain every observation. Invalid bounds, an unrepresentable span or an out-of-range observation raises an error.
