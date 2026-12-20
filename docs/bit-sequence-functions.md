# Bit sequences

`BIT` (also spelled `BITSTRING`) is an immutable sequence of bits, distinct from binary text and `BLOB`. `BITSTRING(value, length)` accepts binary text and pads on the left with zeroes; a length shorter than the input is rejected. `BIT_POSITION(needle, value)` returns the first position using one-based indexing, or zero when absent. `GET_BIT(value, index)` and `SET_BIT(value, index, new_value)` use zero-based indices from the left; the new value must be zero or one. Null arguments propagate. Invalid bit text, out-of-range indices, and invalid arity are rejected.

```sql
SELECT BITSTRING('101', 5);             -- BIT value 00101
SELECT BIT_POSITION('01', '101');       -- 2
SELECT GET_BIT('101', 0);              -- 1
SELECT SET_BIT('101', 1, 1);           -- BIT value 111
SELECT CAST(CAST('101' AS BIT) AS VARCHAR); -- '101'
SELECT BITSTRING_AGG(v) FROM (VALUES (1), (3)) t(v); -- BIT value 101
SELECT LIST_BITSTRING_AGG([1, 3]);     -- BIT value 101
```

`BITSTRING`, `SET_BIT`, `BITSTRING_AGG`, and `LIST_BITSTRING_AGG` now return `ReactiveDB.BitString` values rather than the strings returned by the legacy implementation. Existing binary text inputs remain accepted. Use `CAST(... AS VARCHAR)` in SQL or `ToString()` in C# when binary digits are required as text. `GET_BIT` returns an integer; `BIT_LENGTH`, `LENGTH`, `OCTET_LENGTH`, and `BIT_COUNT` return 64-bit integers for BIT values.

```csharp
using ReactiveDB;

var bits = BitString.Parse("101");
var padded = bits.PadLeft(5);              // 00101
var changed = bits.SetBit(1, true);         // 111; bits remains 101
var packed = bits.ToByteArray();           // { 0xA0 }
var copy = BitString.FromBytes(packed, 3); // equal to bits
var text = copy.ToString();                // "101"
```

The C# representation packs bits most significant first: the first bit occupies `0x80` in the first byte. The logical length is retained separately; unused low bits in the last byte must be zero. `FromBytes` copies its input and requires the minimal byte count and zero padding. An empty sequence is valid. Equality and ordering use the bit sequence, with a shorter prefix ordered first.

SQL casts from `VARCHAR` accept binary digits; casts from `BLOB` include all its bits. Casting a BIT value to `BLOB` left-pads with zero bits to a byte boundary, following `UNBIN` numeric representation. Integer-to-BIT casts use fixed-width two's complement; BIT-to-integer casts reject values wider than the target's unsigned width and interpret a signed full-width value as two's complement. Numeric comparisons do not implicitly convert BIT values.

Durable SQL table cells store a version-tagged JSON value containing the logical bit length and base64-encoded packed bytes. This preserves leading zeroes and distinguishes empty values from NULL across journal and checkpoint recovery.

## Bitwise operations and reductions

For typed BIT values, `&`, `|`, `XOR(left, right)` and unary `~` operate bit by bit and return BIT values. Both binary operands must be BIT values of equal logical length. They are not implicitly converted from binary text or integers. A NULL operand produces NULL before type or length validation; otherwise mixed types and unequal lengths are errors. The leftmost logical bit is the most significant bit, and unused packed padding is kept clear.

`<<` and `>>` shift a BIT value by an integer count, keeping its original width. Bits shifted beyond the ends are discarded and zeroes fill the vacated positions. A count of zero leaves the value unchanged, a count at least as large as its length produces all zeroes, and a negative count is an error. NULL propagates.

```sql
SELECT CAST('101' AS BIT) & CAST('110' AS BIT);  -- 100
SELECT CAST('101' AS BIT) | CAST('110' AS BIT);  -- 111
SELECT XOR(CAST('101' AS BIT), CAST('110' AS BIT)); -- 011
SELECT ~CAST('101' AS BIT);                     -- 010
SELECT CAST('101' AS BIT) << 1;                 -- 010
SELECT CAST('101' AS BIT) >> 1;                 -- 010
```

`BIT_AND`, `BIT_OR` and `BIT_XOR` reduce non-NULL BIT values of equal length, returning a BIT value. They support grouped and windowed aggregation as well as the `LIST_BIT_AND`, `LIST_BIT_OR` and `LIST_BIT_XOR` list reductions. Empty or all-NULL inputs return NULL. Mixing BIT and non-BIT values or combining different bit lengths is an error. These operations also retain their existing integer behavior; BIT values do not implicitly mix with integer values. Results are independent snapshots and do not change as an accumulator continues to update.

```sql
SELECT BIT_AND(v), BIT_OR(v), BIT_XOR(v)
FROM (VALUES (CAST('101' AS BIT)), (CAST('110' AS BIT))) t(v);
-- 100, 111, 011

SELECT LIST_BIT_XOR([CAST('101' AS BIT), CAST('110' AS BIT)]); -- 011
SELECT BIT_OR(v) OVER (ORDER BY n ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)
FROM (VALUES (1, CAST('101' AS BIT)), (2, CAST('110' AS BIT))) t(n, v);
-- 101, 111
```
